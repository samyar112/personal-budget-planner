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
/// Monthly spending limits per category. Spent is read from the ledger on every request, never stored, so it
/// always agrees with the spending pages, including after Plaid edits or removes rows.
/// </summary>
[ApiController]
[Route("api/budgets")]
[Authorize(Policy = AuthSecurityExtensions.VerifiedEmailPolicy)]
public sealed class BudgetsController(AppDbContext db) : ControllerBase
{
    private const decimal MaxLimit = 1_000_000m;

    // Same three months the coverage check treats as enough for a monthly average to mean much.
    private const int SuggestionMonths = 3;

    /// <summary>Spending categories only: money in cannot be over budget.</summary>
    private static readonly IReadOnlySet<string> Budgetable = TransactionCategory.All
        .Where(category => category is not (TransactionCategory.Income or TransactionCategory.TransferIn))
        .ToHashSet();

    /// <summary>
    /// The caller's budgets for the current calendar month (UTC), largest limit first, plus the average monthly
    /// spend over the last three full months for each category with spending, to pre-fill new limits.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<BudgetListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<BudgetListResponse>> List(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var thisMonth = new DateOnly(today.Year, today.Month, 1);

        var budgets = await db.CategoryBudgets
            .AsNoTracking()
            .Where(budget => budget.UserId == userId)
            .ToListAsync(cancellationToken);

        var spent = (await SpendingAsync(userId, thisMonth, thisMonth.AddMonths(1).AddDays(-1), cancellationToken))
            .ToDictionary(category => category.Category, category => category.Amount);

        var history = await SpendingAsync(
            userId, thisMonth.AddMonths(-SuggestionMonths), thisMonth.AddDays(-1), cancellationToken);
        var suggestions = history
            .Where(category => Budgetable.Contains(category.Category))
            .Select(category => new BudgetSuggestionResponse(
                category.Category,
                Math.Round(category.Amount / SuggestionMonths, 0, MidpointRounding.AwayFromZero)))
            .Where(suggestion => suggestion.AverageMonthlySpend > 0)
            .OrderByDescending(suggestion => suggestion.AverageMonthlySpend)
            .ToList();

        return Ok(new BudgetListResponse(
            thisMonth.Year,
            thisMonth.Month,
            budgets
                .Select(budget => ToResponse(budget, spent.GetValueOrDefault(budget.Category)))
                .OrderByDescending(budget => budget.MonthlyLimit)
                .ThenBy(budget => budget.Category)
                .ToList(),
            suggestions));
    }

    /// <summary>
    /// Sets the monthly limit for a category, creating the budget if there is none. The category is a code
    /// from the ledger's set, case-insensitive; income and transfer-in are refused.
    /// </summary>
    [HttpPut("{category}")]
    [ProducesResponseType<BudgetResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<BudgetResponse>> Set(
        string category, SetBudgetRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var code = category.ToUpperInvariant();
        if (!Budgetable.Contains(code))
        {
            ModelState.AddModelError(nameof(category), "This category cannot have a budget.");
        }

        if (request.MonthlyLimit is <= 0 or > MaxLimit)
        {
            ModelState.AddModelError(nameof(request.MonthlyLimit), $"The limit must be above 0 and at most {MaxLimit:N0}.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var budget = await db.CategoryBudgets.SingleOrDefaultAsync(
            candidate => candidate.UserId == userId && candidate.Category == code, cancellationToken);
        if (budget is null)
        {
            budget = new CategoryBudget { UserId = userId, Category = code };
            db.CategoryBudgets.Add(budget);
        }

        budget.MonthlyLimit = Math.Round(request.MonthlyLimit, 2);
        budget.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        var spent = (await SpendingAsync(userId, thisMonth, thisMonth.AddMonths(1).AddDays(-1), cancellationToken))
            .SingleOrDefault(row => row.Category == code)?.Amount ?? 0m;
        return Ok(ToResponse(budget, spent));
    }

    /// <summary>Removes the caller's budget for a category. 404 when there is none.</summary>
    [HttpDelete("{category}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(string category, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var code = category.ToUpperInvariant();
        var budget = await db.CategoryBudgets.SingleOrDefaultAsync(
            candidate => candidate.UserId == userId && candidate.Category == code, cancellationToken);
        if (budget is null)
        {
            return NotFound();
        }

        db.CategoryBudgets.Remove(budget);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>Spending per category across the accounts counted in totals, as the spending pages read it.</summary>
    private Task<List<CategorySpendingResponse>> SpendingAsync(
        Guid userId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        LedgerQueries.SpendingByCategoryAsync(
            LedgerQueries.Counted(db, userId)
                .Where(transaction => transaction.Account.IncludeInTotals)
                .Where(transaction => transaction.Date >= from && transaction.Date <= to),
            cancellationToken);

    private static BudgetResponse ToResponse(CategoryBudget budget, decimal spent) =>
        new(budget.Category, budget.MonthlyLimit, spent, budget.MonthlyLimit - spent);

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub),
            out userId);
}
