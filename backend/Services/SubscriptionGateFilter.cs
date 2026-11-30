using System.Security.Claims;
using backend.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace backend.Services;

/// <summary>
/// The paywall, deny-by-default: registered globally, so every controller action requires an open trial or a
/// paying subscription unless it carries <see cref="AllowWithoutSubscriptionAttribute"/> (or is anonymous).
/// A resource filter runs after authorization and before model binding, so an expired user's upload is never read.
/// Subscription status changes by Stripe webhook, so it is read from the database on each request rather than
/// trusted from the token: one primary-key lookup.
/// </summary>
public sealed class SubscriptionGateFilter(AppDbContext db, ProblemDetailsFactory problems) : IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var metadata = context.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<AllowWithoutSubscriptionAttribute>().Any() || metadata.OfType<IAllowAnonymous>().Any())
        {
            await next();
            return;
        }

        // No signed-in user: authorization has already answered, or the action is open to anyone.
        if (!Guid.TryParse(context.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            await next();
            return;
        }

        var user = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == userId, context.HttpContext.RequestAborted);
        if (user is null || Trial.HasAccess(user, DateTime.UtcNow))
        {
            await next();
            return;
        }

        var problem = problems.CreateProblemDetails(
            context.HttpContext,
            statusCode: StatusCodes.Status402PaymentRequired,
            title: "Subscription required",
            detail: "Your free trial has ended. Subscribe to keep using VaultBudget AI.");
        context.Result = new ObjectResult(problem) { StatusCode = StatusCodes.Status402PaymentRequired };
    }
}

/// <summary>
/// Declares the gate's 402 on every action it applies to, so the OpenAPI document matches what the filter does
/// without hand-adding <c>[ProducesResponseType(402)]</c> to each action.
/// </summary>
public sealed class SubscriptionGateConvention : IActionModelConvention
{
    public void Apply(ActionModel action)
    {
        var attributes = action.Attributes.Concat(action.Controller.Attributes);
        if (attributes.Any(attribute => attribute is AllowWithoutSubscriptionAttribute or IAllowAnonymous))
        {
            return;
        }

        if (!action.Filters.OfType<ProducesResponseTypeAttribute>().Any(produces => produces.StatusCode == StatusCodes.Status402PaymentRequired)
            && !action.Attributes.OfType<ProducesResponseTypeAttribute>().Any(produces => produces.StatusCode == StatusCodes.Status402PaymentRequired))
        {
            action.Filters.Add(new ProducesResponseTypeAttribute(typeof(ProblemDetails), StatusCodes.Status402PaymentRequired));
        }
    }
}
