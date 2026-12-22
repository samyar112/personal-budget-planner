using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using backend.Data;
using backend.DTOs;
using backend.Extensions;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace backend.Controllers;

/// <summary>
/// Savings goals. The target and the amount saved are the user's own figures; the plan beside them is worked out
/// from the ledger on every read and never stored.
/// </summary>
[ApiController]
[Route("api/goals")]
[Authorize(Policy = AuthSecurityExtensions.VerifiedEmailPolicy)]
public sealed class GoalsController(AppDbContext db) : ControllerBase
{
    private const decimal MaxAmount = 1_000_000_000m;
    private const int MaxGoals = 50;
    private const int MaxYearsAhead = 100;

    /// <summary>The caller's goals, oldest first, each with its plan from the average monthly surplus.</summary>
    [HttpGet]
    [ProducesResponseType<GoalListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<GoalListResponse>> List(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var goals = await db.SavingsGoals
            .AsNoTracking()
            .Where(goal => goal.UserId == userId)
            .OrderBy(goal => goal.CreatedAt)
            .ToListAsync(cancellationToken);
        var (surplus, months) = await SurplusAsync(userId, today, cancellationToken);

        return Ok(new GoalListResponse(
            surplus, months, goals.Select(goal => GoalPlan.For(goal, surplus, today)).ToList()));
    }

    /// <summary>Adds a goal. A user can have at most 50.</summary>
    [HttpPost]
    [ProducesResponseType<GoalResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<GoalResponse>> Create(SaveGoalRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Validate(request, currentDate: null, today);
        if (await db.SavingsGoals.CountAsync(goal => goal.UserId == userId, cancellationToken) >= MaxGoals)
        {
            ModelState.AddModelError(nameof(request.Name), $"You can have at most {MaxGoals} goals.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var goal = new SavingsGoal { UserId = userId, Name = request.Name.Trim() };
        Apply(goal, request);
        db.SavingsGoals.Add(goal);
        await db.SaveChangesAsync(cancellationToken);

        var (surplus, _) = await SurplusAsync(userId, today, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, GoalPlan.For(goal, surplus, today));
    }

    /// <summary>Replaces a goal's name, amounts and date. 404 when the caller has no such goal.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<GoalResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GoalResponse>> Update(
        Guid id, SaveGoalRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var goal = await db.SavingsGoals.SingleOrDefaultAsync(
            candidate => candidate.Id == id && candidate.UserId == userId, cancellationToken);
        if (goal is null)
        {
            return NotFound();
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Validate(request, goal.TargetDate, today);
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        Apply(goal, request);
        await db.SaveChangesAsync(cancellationToken);

        var (surplus, _) = await SurplusAsync(userId, today, cancellationToken);
        return Ok(GoalPlan.For(goal, surplus, today));
    }

    /// <summary>Removes a goal. 404 when the caller has no such goal.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var goal = await db.SavingsGoals.SingleOrDefaultAsync(
            candidate => candidate.Id == id && candidate.UserId == userId, cancellationToken);
        if (goal is null)
        {
            return NotFound();
        }

        db.SavingsGoals.Remove(goal);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>A date already on the goal stays valid once it passes, so an overdue goal can still be edited.</summary>
    private void Validate(SaveGoalRequest request, DateOnly? currentDate, DateOnly today)
    {
        var name = request.Name.Trim();
        if (name.Length == 0 || name.Length > SavingsGoal.MaxNameLength)
        {
            ModelState.AddModelError(
                nameof(request.Name), $"Give the goal a name of up to {SavingsGoal.MaxNameLength} characters.");
        }

        if (Math.Round(request.TargetAmount, 2) is <= 0 or > MaxAmount)
        {
            ModelState.AddModelError(
                nameof(request.TargetAmount), $"The target must be above 0 and at most {MaxAmount:N0}.");
        }

        if (request.SavedAmount is < 0 or > MaxAmount)
        {
            ModelState.AddModelError(
                nameof(request.SavedAmount), $"The amount saved must be 0 or more and at most {MaxAmount:N0}.");
        }

        if (request.TargetDate is { } date && date != currentDate
            && (date < today || date > today.AddYears(MaxYearsAhead)))
        {
            ModelState.AddModelError(nameof(request.TargetDate), "Pick a date from today onwards.");
        }
    }

    private static void Apply(SavingsGoal goal, SaveGoalRequest request)
    {
        goal.Name = request.Name.Trim();
        goal.TargetAmount = Math.Round(request.TargetAmount, 2);
        goal.SavedAmount = Math.Round(request.SavedAmount, 2);
        goal.TargetDate = request.TargetDate;
        goal.UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>The health score's surplus: same window, same rows, same accounts.</summary>
    private async Task<(decimal? Surplus, int Months)> SurplusAsync(
        Guid userId, DateOnly today, CancellationToken cancellationToken)
    {
        var start = MonthlyAverages.WindowStart(today);
        var rows = await LedgerQueries.Counted(db, userId)
            .Where(transaction => transaction.Account.IncludeInTotals)
            .Where(transaction => transaction.Date >= start && transaction.Date <= today)
            .ToListAsync(cancellationToken);

        var averages = MonthlyAverages.From(rows, today);
        return averages.MonthsComplete == 0
            ? (null, 0)
            : (Math.Round(averages.Income - averages.Spending, 2, MidpointRounding.AwayFromZero), averages.MonthsComplete);
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub),
            out userId);
}
