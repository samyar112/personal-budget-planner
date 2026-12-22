using System.Text.RegularExpressions;

namespace backend.Services;

/// <summary>
/// The merchant in a stored description, derived when read so that stored rows, dedupe hashes and category
/// rules stay as they are. U.S. Bank card rows read "prefix On MMDDYY city-or-phone ST merchant"; every other
/// description is already the best name there is.
/// </summary>
public static partial class MerchantName
{
    [GeneratedRegex(@"^(?:Debit Purchase - VISA|Recurring Debit Purchase) On \d{6}(?: |$)", RegexOptions.IgnoreCase)]
    private static partial Regex CardPrefix();

    private static readonly HashSet<string> StateCodes =
    [
        "AL", "AK", "AZ", "AR", "CA", "CO", "CT", "DE", "DC", "FL", "GA", "HI", "ID", "IL", "IN", "IA", "KS",
        "KY", "LA", "ME", "MD", "MA", "MI", "MN", "MS", "MO", "MT", "NE", "NV", "NH", "NJ", "NM", "NY", "NC",
        "ND", "OH", "OK", "OR", "PA", "RI", "SC", "SD", "TN", "TX", "UT", "VT", "VA", "WA", "WV", "WI", "WY",
    ];

    /// <summary>Null when a card row names no merchant.</summary>
    public static string? Extract(string description)
    {
        var prefix = CardPrefix().Match(description);
        if (!prefix.Success)
        {
            return description;
        }

        var words = description[prefix.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);

        // From the second word: the city or phone takes at least one, and "LA VISTA" or "DE SOTO" start with a code.
        var state = Array.FindIndex(words, Math.Min(1, words.Length), StateCodes.Contains);
        var name = string.Join(' ', words.Skip(state + 1));
        return name.Length > 0 ? name : null;
    }
}
