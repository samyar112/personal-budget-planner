using System.Text.RegularExpressions;
using backend.Data;
using backend.Models;
using Microsoft.EntityFrameworkCore;

namespace backend.Services;

/// <summary>
/// The user's own category choices. A rule wins over whatever <see cref="TransactionCategorizer"/> says,
/// so the order for a new row is: the user's rule, Plaid's category, keywords, OTHER.
/// </summary>
public static partial class CategoryRules
{
    public const int MaxKeyLength = 510;

    private const string Months =
        "JAN(?:UARY)?|FEB(?:RUARY)?|MAR(?:CH)?|APR(?:IL)?|MAY|JUNE?|JULY?|AUG(?:UST)?|SEP(?:T(?:EMBER)?)?|OCT(?:OBER)?|NOV(?:EMBER)?|DEC(?:EMBER)?";

    /// <summary>
    /// What makes two rows "similar": the same direction of money and the same words. Case, spacing,
    /// punctuation, dates and every token holding a digit (store, card and reference numbers) are ignored.
    /// Money in and money out stay apart, so a refund or an incoming transfer never takes an outgoing rule.
    /// Null when no words are left, so rows that are only numbers are never grouped.
    /// </summary>
    public static string? MatchKey(string description, decimal amount)
    {
        var words = Separators()
            .Split(MonthDates().Replace(description.ToUpperInvariant(), " "))
            .Where(word => word.Length > 0 && !word.Any(char.IsDigit));
        var text = string.Join(' ', words);
        return text.Length == 0 ? null : $"{(amount > 0 ? "IN" : "OUT")} {text}";
    }

    /// <summary>
    /// The category pair for a row the user's choice applies to. The row's subcategory is kept when it belongs
    /// to the chosen category (so a card payment stays uncounted). "Cash &amp; payments to people" is otherwise
    /// money sent to someone, which summaries count; a transfer between own accounts would not be.
    /// </summary>
    public static Categorization Choose(string category, string? subcategory)
    {
        if (category == TransactionCategory.TransferOut)
        {
            return new Categorization(
                category,
                subcategory == TransactionCategory.CashWithdrawal ? subcategory : TransactionCategory.OtherTransferOut);
        }

        return new Categorization(
            category,
            subcategory?.StartsWith(category + "_", StringComparison.Ordinal) == true ? subcategory : null);
    }

    /// <summary>One user's rules, keyed by <see cref="MatchKey"/>.</summary>
    public static Task<Dictionary<string, string>> LoadAsync(AppDbContext db, Guid userId, CancellationToken cancellationToken) =>
        db.CategoryRules
            .AsNoTracking()
            .Where(rule => rule.UserId == userId)
            .ToDictionaryAsync(rule => rule.MatchKey, rule => rule.Category, cancellationToken);

    /// <summary><paramref name="automatic"/>, unless the user has a rule for this payee.</summary>
    public static Categorization Apply(
        IReadOnlyDictionary<string, string> rules, string description, decimal amount, Categorization automatic) =>
        MatchKey(description, amount) is { } key && rules.TryGetValue(key, out var category)
            ? Choose(category, automatic.Subcategory)
            : automatic;

    // A month name next to a day: "OCT 5", "5TH OCTOBER". A lone "MAY" is just a word.
    [GeneratedRegex($@"\b(?:(?:{Months})\.?\s*\d{{1,4}}(?:ST|ND|RD|TH)?|\d{{1,2}}(?:ST|ND|RD|TH)?[\s-]*(?:{Months}))\b")]
    private static partial Regex MonthDates();

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex Separators();
}
