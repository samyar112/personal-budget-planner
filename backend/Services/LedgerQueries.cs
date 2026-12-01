using backend.Data;
using backend.DTOs;
using backend.Models;
using Microsoft.EntityFrameworkCore;

namespace backend.Services;

/// <summary>
/// Ledger queries shared by more than one endpoint, so figures that must agree (spending by category and
/// budget spent) come from one definition rather than two copies.
/// </summary>
public static class LedgerQueries
{
    /// <summary>The user's rows that summaries count. Callers add the account and date filters they need.</summary>
    public static IQueryable<Transaction> Counted(AppDbContext db, Guid userId) =>
        db.Transactions
            .AsNoTracking()
            .Where(transaction => transaction.UserId == userId)
            .Where(TransactionCategory.CountedInSummaries);

    /// <summary>
    /// Spending per category in <paramref name="rows"/>, unordered. Refunds net against their own category;
    /// rows with no category are OTHER.
    /// </summary>
    public static Task<List<CategorySpendingResponse>> SpendingByCategoryAsync(
        IQueryable<Transaction> rows, CancellationToken cancellationToken) =>
        rows
            .Where(TransactionCategory.IsSpending)
            .GroupBy(transaction => transaction.Category ?? TransactionCategory.Other)
            .Select(group => new CategorySpendingResponse(group.Key, -group.Sum(transaction => transaction.Amount)))
            .ToListAsync(cancellationToken);
}
