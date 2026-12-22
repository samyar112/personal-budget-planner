using System.Globalization;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace backend.Services;

/// <summary>
/// One transaction line read from a statement. Amount uses the ledger sign: negative is money out.
/// <c>FirstLine</c> is set only when <c>Description</c> had a merchant name appended: it is the description
/// without it, which identifies the row, so a re-upload matches rows imported before names were read.
/// </summary>
public sealed record StatementLine(DateOnly Date, string Description, decimal Amount, string? FirstLine = null);

/// <summary>A parsed statement: the account's last four digits and its transaction lines, in statement order.</summary>
public sealed record ParsedStatement(string Mask, IReadOnlyList<StatementLine> Lines);

/// <summary>Thrown when a file is not a statement this parser supports. The message is safe to show the user.</summary>
public sealed class StatementRejectedException(string message) : Exception(message);

/// <summary>
/// Reads two statement layouts. The generic one: an "Account ending in 1234" line, then a table headed
/// "Date Description Amount" whose rows are <c>MM/dd/yyyy</c>, free text, and a signed amount such as
/// <c>-1,234.56</c>. Anything else is rejected rather than guessed at. Lines after the header that do not
/// start with a date (page footers, totals) are skipped; a line that starts with a date but does not parse
/// rejects the whole file, so a half-read statement never reaches the ledger.
/// The U.S. Bank checking layout: an "Account Number 1-234-5678-9012" line, a "Statement Period" of
/// "Mon dd, yyyy through Mon dd, yyyy", then sections of <c>Mon dd</c> rows (no year; it comes from the period)
/// under a "Date Description of Transaction" header, where a trailing minus on the amount means money out.
/// Only each row's first line is kept, because the continuation lines carry reference and card identifiers.
/// The one exception: a card purchase's first line usually names only a city or phone number, and the next line
/// is <c>MERCHANT REF # digits</c>. The text before "REF #" is appended to the description, only when the line
/// has exactly that shape (a page break can separate it from its row). The reference number is never kept.
/// The file is read in memory and never stored; only the lines and the last four digits leave this class.
/// </summary>
public static partial class StatementParser
{
    public const int MaxBytes = 5 * 1024 * 1024;
    public const int MaxPages = 50;
    public const int MaxDescriptionLength = 500;

    public const string UnrecognisedMessage =
        "This statement layout is not supported. Upload a statement with an \"Account ending in\" line and a Date, Description, Amount table.";

    public static ParsedStatement Parse(Stream pdf)
    {
        using var buffer = new MemoryStream();
        pdf.CopyTo(buffer);
        var bytes = buffer.ToArray();
        if (bytes.Length == 0 || bytes.Length > MaxBytes)
        {
            throw new StatementRejectedException($"The file must be a PDF of at most {MaxBytes / (1024 * 1024)} MB.");
        }

        if (!bytes.AsSpan().StartsWith("%PDF-"u8))
        {
            throw new StatementRejectedException("The file is not a PDF.");
        }

        List<string> text;
        try
        {
            using var document = PdfDocument.Open(bytes);
            if (document.NumberOfPages > MaxPages)
            {
                throw new StatementRejectedException($"The statement has more than {MaxPages} pages.");
            }

            text = document.GetPages().SelectMany(TextLines).ToList();
        }
        catch (StatementRejectedException)
        {
            throw;
        }
        catch (Exception)
        {
            // Malformed, encrypted or otherwise unreadable. PdfPig's exception text is not shown to the user.
            throw new StatementRejectedException("The PDF could not be read. It may be damaged or password-protected.");
        }

        return ParseText(text);
    }

    /// <summary>The layout rules, applied to the statement's text lines in reading order.</summary>
    public static ParsedStatement ParseText(IReadOnlyList<string> text)
    {
        var cleaned = text.Select(raw => Whitespace().Replace(raw, " ").Trim()).ToList();
        return cleaned.Any(line => UsBankHeader().IsMatch(line)) ? ParseUsBank(cleaned) : ParseGeneric(text);
    }

    private static ParsedStatement ParseUsBank(IReadOnlyList<string> text)
    {
        var period = UsBankPeriod().Match(string.Join(' ', text));
        var mask = text.Select(line => UsBankAccount().Match(line)).FirstOrDefault(match => match.Success);
        if (!period.Success || mask is null
            || !TryDate(period.Groups[1].Value, period.Groups[2].Value, period.Groups[3].Value, out var start)
            || !TryDate(period.Groups[4].Value, period.Groups[5].Value, period.Groups[6].Value, out var end))
        {
            throw new StatementRejectedException(UnrecognisedMessage);
        }

        var inTable = false;
        var lines = new List<StatementLine>();
        for (var index = 0; index < text.Count; index++)
        {
            var line = text[index];
            if (UsBankHeader().IsMatch(line))
            {
                inTable = true;
                continue;
            }

            // Section totals, the fee summary and the daily balances end the table; only a header reopens it.
            if (UsBankTableEnd().IsMatch(line))
            {
                inTable = false;
                continue;
            }

            if (!inTable || UsBankRow().Match(line) is not { Success: true } row)
            {
                continue;
            }

            var date = new[] { start.Year, end.Year }
                .Distinct()
                .Select(year => TryDate(row.Groups["month"].Value, row.Groups["day"].Value, year.ToString(CultureInfo.InvariantCulture), out var d) ? d : (DateOnly?)null)
                .FirstOrDefault(d => d is not null && d >= start.AddDays(-31) && d <= end.AddDays(31));
            var amountText = row.Groups["amount"].Value.Replace(",", "");
            if (date is null || !decimal.TryParse(amountText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
            {
                throw new StatementRejectedException(UnrecognisedMessage);
            }

            var description = row.Groups["description"].Value.Trim();
            string? firstLine = null;
            if (UsBankCardPurchase().IsMatch(description)
                && index + 1 < text.Count
                && UsBankMerchantLine().Match(text[index + 1]) is { Success: true } merchant)
            {
                firstLine = description;
                description = $"{description} {merchant.Groups["merchant"].Value}";
            }

            if (description.Length > MaxDescriptionLength)
            {
                description = description[..MaxDescriptionLength];
            }

            lines.Add(new StatementLine(date.Value, description, row.Groups["minus"].Success ? -amount : amount, firstLine));
        }

        if (lines.Count == 0)
        {
            throw new StatementRejectedException(UnrecognisedMessage);
        }

        return new ParsedStatement(mask.Groups[1].Value, lines);
    }

    private static bool TryDate(string month, string day, string year, out DateOnly date) =>
        DateOnly.TryParseExact($"{month} {day} {year}", ["MMM d yyyy", "MMM dd yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static ParsedStatement ParseGeneric(IReadOnlyList<string> text)
    {
        string? mask = null;
        var inTable = false;
        var lines = new List<StatementLine>();
        foreach (var raw in text)
        {
            var line = Whitespace().Replace(raw, " ").Trim();
            if (mask is null && AccountEnding().Match(line) is { Success: true } ending)
            {
                mask = ending.Groups[1].Value;
                continue;
            }

            if (Header().IsMatch(line))
            {
                // The header repeats on every page.
                inTable = true;
                continue;
            }

            if (!inTable || !StartsWithDate().IsMatch(line))
            {
                continue;
            }

            var row = Row().Match(line);
            if (!row.Success
                || !DateOnly.TryParseExact(row.Groups["date"].Value, "MM/dd/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                || !decimal.TryParse(row.Groups["amount"].Value.Replace("$", "").Replace(",", ""), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
            {
                throw new StatementRejectedException(UnrecognisedMessage);
            }

            var description = row.Groups["description"].Value.Trim();
            if (description.Length > MaxDescriptionLength)
            {
                description = description[..MaxDescriptionLength];
            }

            lines.Add(new StatementLine(date, description, amount));
        }

        if (mask is null || lines.Count == 0)
        {
            throw new StatementRejectedException(UnrecognisedMessage);
        }

        return new ParsedStatement(mask, lines);
    }

    /// <summary>Groups a page's words into lines by baseline, top to bottom, each read left to right.</summary>
    private static IEnumerable<string> TextLines(Page page) =>
        page.GetWords()
            .GroupBy(word => Math.Round(word.BoundingBox.Bottom))
            .OrderByDescending(group => group.Key)
            .Select(group => string.Join(' ', group.OrderBy(word => word.BoundingBox.Left).Select(word => word.Text)));

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    private const string Month = "Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec";

    [GeneratedRegex(@"^Date Description of Transaction\b", RegexOptions.IgnoreCase)]
    private static partial Regex UsBankHeader();

    [GeneratedRegex(@"^(Total\b|Balance Summary)", RegexOptions.IgnoreCase)]
    private static partial Regex UsBankTableEnd();

    [GeneratedRegex($@"\b({Month}) (\d{{1,2}}), (\d{{4}}) through ({Month}) (\d{{1,2}}), (\d{{4}})\b")]
    private static partial Regex UsBankPeriod();

    // Last four digits of "Account Number 1-234-5678-9012". The "Account Number:" heading has a colon and no digits.
    [GeneratedRegex(@"\bAccount Number (?:\d[- ]?){6,}(\d{4})\b", RegexOptions.IgnoreCase)]
    private static partial Regex UsBankAccount();

    [GeneratedRegex($@"^(?<month>{Month}) (?<day>\d{{1,2}}) (?<description>.+?)(?: \d{{10}})?(?: \$)? (?<amount>\d{{1,3}}(?:,\d{{3}})*\.\d{{2}})(?<minus>-)?$")]
    private static partial Regex UsBankRow();

    [GeneratedRegex(@"^(Debit Purchase - VISA|Recurring Debit Purchase) On ", RegexOptions.IgnoreCase)]
    private static partial Regex UsBankCardPurchase();

    // The reference is matched only to recognise the line; the short token some rows end with is dropped too.
    [GeneratedRegex(@"^(?<merchant>.+?) REF ?# ?\d{10,}(?: [A-Za-z0-9]{1,8})?$")]
    private static partial Regex UsBankMerchantLine();

    [GeneratedRegex(@"\bAccount\s+ending\s+in\s+(\d{4})\b", RegexOptions.IgnoreCase)]
    private static partial Regex AccountEnding();

    [GeneratedRegex(@"^Date Description Amount$", RegexOptions.IgnoreCase)]
    private static partial Regex Header();

    [GeneratedRegex(@"^\d{2}/\d{2}/\d{4}\b")]
    private static partial Regex StartsWithDate();

    [GeneratedRegex(@"^(?<date>\d{2}/\d{2}/\d{4}) (?<description>.+) (?<amount>-?\$?\d{1,3}(?:,\d{3})*\.\d{2})$")]
    private static partial Regex Row();
}
