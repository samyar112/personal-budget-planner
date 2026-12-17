using backend.DTOs;
using backend.Services;

namespace backend.Tests;

/*
 * Test cases:
 * 1. The allowed numbers hold the payload's figures, the savings rate as a percentage, the counts and the 20% guideline.
 * 2. The number check accepts exact and rounded values and rejects an invented one.
 * 3. A valid reply keeps its summary and every insight, in the model's order.
 * 4. An insight with a number the payload does not hold is dropped; the others stay.
 * 5. An insight with prohibited wording or over the length limit is dropped.
 * 6. A summary that fails is dropped on its own; the insights stay.
 * 7. A reply that is not JSON, has no insights array or has no valid insight yields null.
 * 8. A reply wrapped in a markdown code fence is still read.
 * 9. At most five insights are kept.
 * 10. A negative net figure may be written as a positive amount.
 * 11. With no complete month, a data gap says so; with no income, a data gap says why spending is not compared.
 */
public sealed class AiTipsCheckTests
{
    private static AiPayload Payload(
        decimal? income,
        decimal? spending,
        decimal? savingsRate,
        IReadOnlyList<PayloadCategory>? categories = null,
        IReadOnlyList<PayloadRecurring>? recurring = null,
        int months = 3) =>
        new(
            "1.0",
            new DateOnly(2026, 11, 26),
            new PayloadCoverage(["checking"], months),
            [
                new PayloadMetric(AiPayloadBuilder.IncomeMonthlyMean, income, AiPayloadBuilder.Usd),
                new PayloadMetric(AiPayloadBuilder.SpendingMonthlyMean, spending, AiPayloadBuilder.Usd),
                new PayloadMetric(AiPayloadBuilder.NetCashFlowMean, income - spending, AiPayloadBuilder.Usd),
                new PayloadMetric(AiPayloadBuilder.SavingsRate, savingsRate, AiPayloadBuilder.Ratio),
            ],
            categories ?? [],
            recurring ?? []);

    private static AiPayload Typical() => Payload(
        3000m,
        2700m,
        0.1m,
        [new PayloadCategory("RENT_AND_UTILITIES", 1200m), new PayloadCategory("FOOD_AND_DRINK", 412.35m)],
        [
            new PayloadRecurring("ENTERTAINMENT", "monthly", 15.49m, true),
            new PayloadRecurring("RENT_AND_UTILITIES", "monthly", 1200m, false),
        ]);

    private static string Reply(string? summary, params (string Title, string Text)[] insights) =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            summary = summary ?? "",
            insights = insights.Select(insight => new { title = insight.Title, text = insight.Text }),
        });

    private static IReadOnlyList<decimal> Allowed() => AiTips.AllowedNumbers(Typical());

    [Fact]
    public void AllowedNumbers_HoldPayloadFigures_RatePercent_Counts_AndGuideline()
    {
        var allowed = Allowed();

        Assert.Contains(3000m, allowed);
        Assert.Contains(412.35m, allowed);
        Assert.Contains(15.49m, allowed);
        Assert.Contains(10m, allowed); // savings rate 0.1 written as 10%
        Assert.Contains(2m, allowed); // two recurring streams
        Assert.Contains(20m, allowed);
        Assert.DoesNotContain(500m, allowed);
    }

    [Theory]
    [InlineData("You spend about $412.35 on food.", true)]
    [InlineData("You spend about $412 on food.", true)]
    [InlineData("You spend about $1,200 on rent.", true)]
    [InlineData("You save about 10% of your income.", true)]
    [InlineData("You spend about $500 on food.", false)]
    [InlineData("Try the 50/30/20 rule.", false)]
    public void NumbersAllowed_AcceptsKnownAndRounded_RejectsInvented(string text, bool expected)
    {
        Assert.Equal(expected, AiTips.NumbersAllowed(text, Allowed()));
    }

    [Fact]
    public void Validate_ValidReply_KeepsSummaryAndInsightsInOrder()
    {
        var reply = Reply(
            "You earn $3,000 a month and spend $2,700.",
            ("Rent", "Rent and utilities take $1,200 a month."),
            ("Food", "Food and drink is about $412.35 a month."),
            ("Savings", "You save about 10% of your income."));

        var analysis = AiTips.Validate(reply, Allowed())!;

        Assert.Equal("You earn $3,000 a month and spend $2,700.", analysis.Summary);
        Assert.Equal(["Rent", "Food", "Savings"], analysis.Tips.Select(tip => tip.Title));
        Assert.Equal(["insight-1", "insight-2", "insight-3"], analysis.Tips.Select(tip => tip.Id));
    }

    [Fact]
    public void Validate_DropsAnInsightWithAnInventedNumber_KeepsTheOthers()
    {
        var reply = Reply(null,
            ("Food", "Food and drink is about $500 a month."),
            ("Rent", "Rent and utilities take $1,200 a month."));

        var analysis = AiTips.Validate(reply, Allowed())!;

        Assert.Equal(["Rent"], analysis.Tips.Select(tip => tip.Title));
    }

    [Fact]
    public void Validate_DropsProhibitedWording_AndOverLongText()
    {
        var reply = Reply(null,
            ("Invest", "Put your spare $412 into stocks."),
            ("Long", new string('a', AiTips.MaxTextLength + 1)),
            ("Rent", "Rent and utilities take $1,200 a month."));

        var analysis = AiTips.Validate(reply, Allowed())!;

        Assert.Equal(["Rent"], analysis.Tips.Select(tip => tip.Title));
    }

    [Fact]
    public void Validate_FailingSummary_IsDroppedAlone()
    {
        var reply = Reply("You earn $9,999 a month.", ("Rent", "Rent and utilities take $1,200 a month."));

        var analysis = AiTips.Validate(reply, Allowed())!;

        Assert.Null(analysis.Summary);
        Assert.Single(analysis.Tips);
    }

    [Theory]
    [InlineData("Here is your analysis: save more.")]
    [InlineData("{\"summary\":\"hi\"}")]
    [InlineData("{\"summary\":\"hi\",\"insights\":[{\"title\":\"A\",\"text\":\"Spend $9,999.\"}]}")]
    [InlineData("{\"summary\":\"hi\",\"insights\":[]}")]
    public void Validate_NotJson_OrNoValidInsight_IsNull(string reply)
    {
        Assert.Null(AiTips.Validate(reply, Allowed()));
    }

    [Fact]
    public void Validate_ReadsAReplyInACodeFence()
    {
        var reply = "```json\n" + Reply(null, ("Rent", "Rent and utilities take $1,200 a month.")) + "\n```";

        Assert.Single(AiTips.Validate(reply, Allowed())!.Tips);
    }

    [Fact]
    public void Validate_KeepsAtMostFiveInsights()
    {
        var insights = Enumerable.Range(0, 8).Select(_ => ("Rent tip", "Rent and utilities take $1,200 a month.")).ToArray();

        Assert.Equal(AiTips.MaxInsights, AiTips.Validate(Reply(null, insights), Allowed())!.Tips.Count);
    }

    [Fact]
    public void AllowedNumbers_NegativeNet_MayBeWrittenAsAPositiveAmount()
    {
        var payload = Payload(2000m, 2500m, -0.25m);

        Assert.True(AiTips.NumbersAllowed("You spend $500 more than you earn.", AiTips.AllowedNumbers(payload)));
    }

    [Fact]
    public void DataGaps_NoCompleteMonth_SaysSo()
    {
        var payload = Payload(null, null, null, months: 0);

        Assert.Contains(AiTips.DataGaps(payload), gap => gap.Contains("no complete month"));
    }

    [Fact]
    public void DataGaps_NoIncome_SaysSpendingIsNotCompared()
    {
        var payload = Payload(0m, 3500m, null, [new PayloadCategory("RENT_AND_UTILITIES", 1500m)]);

        Assert.Contains(AiTips.DataGaps(payload), gap => gap.StartsWith("No income was found"));
    }
}
