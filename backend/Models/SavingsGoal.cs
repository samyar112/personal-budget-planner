namespace backend.Models;

/// <summary>
/// Something a user is saving for. <c>SavedAmount</c> is entered by the user: the ledger cannot say which money
/// is set aside for which goal. The plan (monthly amount, finish date) is never stored.
/// </summary>
public class SavingsGoal
{
    public const int MaxNameLength = 100;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    /// <summary>The user's own words. Never part of the AI payload.</summary>
    public required string Name { get; set; }

    public decimal TargetAmount { get; set; }
    public decimal SavedAmount { get; set; }
    public DateOnly? TargetDate { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
