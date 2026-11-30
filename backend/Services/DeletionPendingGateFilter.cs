using System.Security.Claims;
using backend.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace backend.Services;

/// <summary>
/// Deny-by-default lock for an account awaiting deletion: every action answers 403 unless it carries
/// <see cref="AllowWhileDeletionPendingAttribute"/> (or is anonymous). Registered ahead of the paywall, so a pending
/// user is told about the deletion rather than asked to pay. Billing is locked on purpose: subscribing again would
/// create a Stripe customer for an account about to be purged.
/// </summary>
public sealed class DeletionPendingGateFilter(AppDbContext db, ProblemDetailsFactory problems) : IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var metadata = context.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<AllowWhileDeletionPendingAttribute>().Any() || metadata.OfType<IAllowAnonymous>().Any()
            || !Guid.TryParse(context.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            await next();
            return;
        }

        var pending = await db.Users
            .AsNoTracking()
            .AnyAsync(user => user.Id == userId && user.DeletionRequestedAt != null, context.HttpContext.RequestAborted);
        if (!pending)
        {
            await next();
            return;
        }

        var problem = problems.CreateProblemDetails(
            context.HttpContext,
            statusCode: StatusCodes.Status403Forbidden,
            title: "Account deletion pending",
            detail: "This account is scheduled for deletion. Restore it to keep using VaultBudget AI.");
        context.Result = new ObjectResult(problem) { StatusCode = StatusCodes.Status403Forbidden };
    }
}
