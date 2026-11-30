using System.Security.Claims;
using backend.DTOs;
using backend.Extensions;
using backend.Data;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace backend.Controllers;

/// <summary>
/// Self-service account deletion. Confirmed with an emailed code rather than a password, because Google users have
/// none. Reachable after the trial ends: leaving must never require paying.
/// </summary>
[ApiController]
[Route("api/account")]
[Authorize]
[AllowWithoutSubscription]
public sealed class AccountController(
    AppDbContext db,
    LoginCodeService codes,
    AccountDeletionService deletion,
    IHostEnvironment environment) : ControllerBase
{
    private const string AdminRefused = "Admin accounts cannot be deleted here.";

    /// <summary>
    /// Emails a deletion code once the retyped email matches the account (400 otherwise, and nothing is sent).
    /// The caller is already signed in, so a mismatch reveals nothing about other accounts. 403 for admins, who
    /// would otherwise risk locking out the last admin.
    /// </summary>
    [EnableRateLimiting(AuthSecurityExtensions.ResendLoginCodeRateLimitPolicy)]
    [HttpPost("deletion/code")]
    [ProducesResponseType<DeletionCodeResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<DeletionCodeResponse>> RequestDeletionCode(
        [FromBody] RequestDeletionCodeRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        if (user.Role == UserRole.Admin)
        {
            return Problem(AdminRefused, statusCode: StatusCodes.Status403Forbidden);
        }

        // Stored emails are already trimmed and lower-case (see register and Google sign-in).
        if (request.Email?.Trim().ToLowerInvariant() != user.Email)
        {
            return Problem("That email doesn't match your account.", statusCode: StatusCodes.Status400BadRequest);
        }

        var challenge = await codes.IssueAsync(user, LoginChallengePurpose.DeleteAccount, cancellationToken);
        return Accepted(new DeletionCodeResponse(challenge.ChallengeId, challenge.ResendAvailableAt));
    }

    /// <summary>
    /// Checks the code, disconnects Stripe and Plaid, schedules the purge and signs the user out everywhere.
    /// 400 for a wrong or expired code; 423 once wrong codes lock the account; 502 when Stripe or Plaid fails,
    /// in which case the account is not scheduled and the user can retry.
    /// </summary>
    [EnableRateLimiting(AuthSecurityExtensions.VerifyLoginCodeRateLimitPolicy)]
    [HttpPost("deletion")]
    [ProducesResponseType<DeletionScheduledResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status423Locked)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<ActionResult<DeletionScheduledResponse>> ConfirmDeletion(
        [FromBody] ConfirmDeletionRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var verified = await codes.VerifyAsync(
            request.ChallengeId, request.Code, LoginChallengePurpose.DeleteAccount, userId, cancellationToken);
        if (verified.Status == LoginCodeStatus.Locked)
        {
            return Problem(
                "Your account is temporarily locked after too many wrong codes. Try again later.",
                statusCode: StatusCodes.Status423Locked);
        }

        if (verified.Status != LoginCodeStatus.Success)
        {
            return Problem(
                "That code is incorrect or has expired. Request a new one.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var result = await deletion.RequestAsync(userId, cancellationToken);
        switch (result.Status)
        {
            case AccountDeletionStatus.Scheduled:
                AuthCookie.ClearAll(Response, environment.IsDevelopment());
                return Ok(new DeletionScheduledResponse(result.PurgeAt!.Value));
            case AccountDeletionStatus.StripeFailed:
                return Problem(
                    "We could not cancel your subscription with Stripe, so nothing was deleted. Try again in a few minutes.",
                    statusCode: StatusCodes.Status502BadGateway);
            case AccountDeletionStatus.PlaidFailed:
                return Problem(
                    "We could not disconnect one of your banks at Plaid, so your account was not deleted. "
                    + "Try again in a few minutes.",
                    statusCode: StatusCodes.Status502BadGateway);
            case AccountDeletionStatus.Refused:
                return Problem(AdminRefused, statusCode: StatusCodes.Status403Forbidden);
            default:
                return Unauthorized();
        }
    }

    /// <summary>Cancels a pending deletion. Signing in again is the proof: sessions from before the request are refused.</summary>
    [HttpPost("restore")]
    [AllowWhileDeletionPending]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Restore(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        await deletion.RestoreAsync(userId, cancellationToken);
        return NoContent();
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
}
