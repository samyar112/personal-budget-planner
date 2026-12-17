using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using backend.DTOs;

namespace backend.Services;

/// <summary>The model's analysis after the output check: an optional summary and at least one insight.</summary>
public sealed record AiAnalysis(string? Summary, IReadOnlyList<AiTip> Tips);

/// <summary>
/// The prompt and the check on the model's reply. The model writes the analysis from the payload; nothing here
/// chooses or writes advice. Pure functions, so each can be tested without a database or a network.
/// </summary>
public static partial class AiTips
{
    public const string PromptVersion = "tips.v2";
    public const string SourceAi = "ai";
    public const string SourceUnavailable = "unavailable";
    public const int MaxInsights = 5;
    public const int MaxTitleLength = 80;
    public const int MaxTextLength = 400;
    public const int MaxSummaryLength = 600;

    /// <summary>The one benchmark the prompt lets the model name besides the payload's own figures.</summary>
    private const decimal SavingsGuidelinePercent = 20m;

    public const string SystemPrompt =
        """
        You analyse one person's monthly finances. You are given a JSON "payload": monthly means for income,
        spending, net cash flow and savings rate, average monthly spending per category, and recurring charges
        (category, cadence, monthly cost). It holds no names, merchants or account details.
        - Write a short summary (1 to 3 sentences) of their overall position.
        - Then give 3 to 5 insights, most important first: where the money goes, what stands out, what to do
          about it this month. Each has a short title and a plain, friendly text in the second person.
        - Use only figures that appear in the payload, written as they appear. Do not calculate new figures,
          totals, percentages or projections. The common 20% savings guideline may be named.
        - Do not guess at anything the payload does not show (balances, debts, goals, job, location).
        - No investment, product, tax, insurance or legal advice. Do not promise outcomes. You are not a licensed
          financial adviser and must not claim to be.
        - Summary at most 600 characters, title at most 80, text at most 400.
        Reply with JSON only: {"summary":"...","insights":[{"title":"...","text":"..."}]}
        """;

    /// <summary>The reply's JSON schema, sent to providers that enforce structured output.</summary>
    public const string ReplySchema =
        """
        {
          "type": "object",
          "properties": {
            "summary": { "type": "string" },
            "insights": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "title": { "type": "string" },
                  "text": { "type": "string" }
                },
                "required": ["title", "text"],
                "additionalProperties": false
              }
            }
          },
          "required": ["summary", "insights"],
          "additionalProperties": false
        }
        """;

    /// <summary>Digits with optional thousands separators and decimals: 1,234.56 or 12.3 or 20.</summary>
    [GeneratedRegex(@"\d[\d,]*(?:\.\d+)?")]
    private static partial Regex Number();

    [GeneratedRegex(
        @"\b(guarantee[sd]?|stocks?|crypto\w*|bitcoin|etfs?|index funds?|ticker|invest(?:ing|ment)? in|tax(?:es)?|legal|lawyer|insurance|loan offers?|urgent(?:ly)?|immediately|act now)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex Prohibited();

    /// <summary>
    /// Every figure the model may write: what the payload holds, the savings rate as a percentage, the counts
    /// and the 20% guideline. Anything else in a reply is an invented number.
    /// </summary>
    public static IReadOnlyList<decimal> AllowedNumbers(AiPayload payload)
    {
        var numbers = new List<decimal> { SavingsGuidelinePercent, payload.Coverage.MonthsComplete, payload.AsOf.Year };
        foreach (var metric in payload.Metrics.Where(metric => metric.Value is not null))
        {
            var value = Math.Abs(metric.Value!.Value);
            numbers.Add(value);
            if (metric.Unit == AiPayloadBuilder.Ratio)
            {
                numbers.Add(value * 100m);
            }
        }

        numbers.AddRange(payload.Categories.Select(category => Math.Abs(category.MonthlyMean)));
        numbers.AddRange(payload.Recurring.Select(stream => Math.Abs(stream.MonthlyCost)));
        numbers.Add(payload.Recurring.Count);
        numbers.Add(payload.Recurring.Count(stream => stream.IsSubscription));
        return numbers;
    }

    /// <summary>
    /// The model's reply checked insight by insight, failing closed. An insight survives only if it fits the
    /// length limits, uses no number outside <paramref name="allowed"/> and has no prohibited wording. A summary
    /// that fails is dropped on its own. Returns null when no insight survives, which the caller shows as
    /// "unavailable"; one bad insight costs only that insight.
    /// </summary>
    public static AiAnalysis? Validate(string reply, IReadOnlyList<decimal> allowed)
    {
        var tips = new List<AiTip>();
        string? summary = null;

        try
        {
            using var document = JsonDocument.Parse(StripCodeFence(reply));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("insights", out var items)
                || items.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            if (TryString(root, "summary", out var candidateSummary) && Acceptable(candidateSummary, MaxSummaryLength, allowed))
            {
                summary = candidateSummary.Trim();
            }

            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || !TryString(item, "title", out var title)
                    || !TryString(item, "text", out var text)
                    || !Acceptable(title, MaxTitleLength, allowed)
                    || !Acceptable(text, MaxTextLength, allowed))
                {
                    continue;
                }

                tips.Add(new AiTip($"insight-{tips.Count + 1}", title.Trim(), text.Trim()));
                if (tips.Count == MaxInsights)
                {
                    break;
                }
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return tips.Count == 0 ? null : new AiAnalysis(summary, tips);
    }

    private static bool Acceptable(string text, int maxLength, IReadOnlyList<decimal> allowed) =>
        text.Length <= maxLength && !Prohibited().IsMatch(text) && NumbersAllowed(text, allowed);

    /// <summary>What the analysis cannot cover, said plainly instead of guessed at.</summary>
    public static IReadOnlyList<string> DataGaps(AiPayload payload)
    {
        var months = payload.Coverage.MonthsComplete;
        var gaps = new List<string>();
        if (months == 0)
        {
            gaps.Add("There is no complete month of data yet. The analysis will appear once a full month has synced.");
        }
        else if (months < 3)
        {
            gaps.Add($"The analysis uses {months} complete month{(months == 1 ? "" : "s")} of data, so the averages may still shift.");
        }

        if (months > 0 && !(Metric(payload, AiPayloadBuilder.IncomeMonthlyMean) > 0m))
        {
            gaps.Add("No income was found in your linked accounts, so spending can't be compared with income.");
        }

        gaps.Add("Account balances and debt interest rates are never shared, so the analysis does not cover them.");
        return gaps;
    }

    /// <summary>
    /// Every number written in <paramref name="text"/> must equal an allowed value, either exactly or rounded to
    /// a whole number or one decimal, so "$412" for 412.35 passes and "$500" does not.
    /// </summary>
    public static bool NumbersAllowed(string text, IReadOnlyList<decimal> allowed)
    {
        foreach (Match match in Number().Matches(text))
        {
            var value = decimal.Parse(match.Value.Replace(",", ""), CultureInfo.InvariantCulture);
            var known = allowed.Any(number =>
                value == number
                || value == Math.Round(number, 0, MidpointRounding.AwayFromZero)
                || value == Math.Round(number, 1, MidpointRounding.AwayFromZero));
            if (!known)
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryString(JsonElement item, string name, out string value)
    {
        value = "";
        if (!item.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = property.GetString() ?? "";
        return value.Trim().Length > 0;
    }

    /// <summary>Some models wrap JSON in a markdown code fence even when asked not to.</summary>
    private static string StripCodeFence(string reply)
    {
        var text = reply.Trim();
        if (!text.StartsWith("```", StringComparison.Ordinal))
        {
            return text;
        }

        var firstLine = text.IndexOf('\n');
        var lastFence = text.LastIndexOf("```", StringComparison.Ordinal);
        return firstLine >= 0 && lastFence > firstLine ? text[(firstLine + 1)..lastFence] : text;
    }

    private static decimal? Metric(AiPayload payload, string id) =>
        payload.Metrics.FirstOrDefault(metric => metric.Id == id)?.Value;
}
