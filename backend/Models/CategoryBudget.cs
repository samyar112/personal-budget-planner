namespace backend.Models;

/// <summary>
/// A standing monthly spending limit for one category. One row per user and category; the limit applies to
/// every calendar month. Spending against it is never stored: it is read from the ledger each time.
/// </summary>
public class CategoryBudget
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    /// <summary>A primary code from <see cref="TransactionCategory.All"/>, never an income one.</summary>
    public required string Category { get; set; }

    public decimal MonthlyLimit { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
