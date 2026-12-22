namespace backend.Models;

/// <summary>The category one user chose for one payee, applied to that payee's later rows.</summary>
public class CategoryRule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    /// <summary>See <see cref="backend.Services.CategoryRules.MatchKey"/>.</summary>
    public required string MatchKey { get; set; }

    /// <summary>A code from <see cref="TransactionCategory.All"/>.</summary>
    public required string Category { get; set; }
}
