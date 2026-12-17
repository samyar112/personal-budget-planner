using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using backend.Data;
using backend.DTOs;
using backend.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace backend.Services;

public enum TipsOutcome
{
    Generated,
    PrivacyBlocked,
    DailyLimitReached,
}

public sealed record TipsResult(TipsOutcome Outcome, AiTipsResponse? Response = null);

/// <summary>
/// Builds the payload, refuses if the privacy check did not pass, asks the model to analyse it, checks the reply
/// and returns "unavailable" whenever the model is off, fails or is wrong. Every generation is stored, which is both the consent record and the daily-limit count.
/// </summary>
public sealed class AiTipsService(
    AppDbContext db,
    AiPayloadBuilder payloadBuilder,
    IAdvisorModel model,
    IOptions<AiAdvisorOptions> options,
    ILogger<AiTipsService> logger)
{
    public async Task<TipsResult> GenerateAsync(Guid userId, DateTime now, CancellationToken cancellationToken)
    {
        var dayStart = now.Date;
        var usedToday = await db.AiRecommendations
            .CountAsync(row => row.UserId == userId && row.CreatedAt >= dayStart, cancellationToken);
        if (usedToday >= options.Value.DailyLimitPerUser)
        {
            return new TipsResult(TipsOutcome.DailyLimitReached);
        }

        var built = await payloadBuilder.BuildAsync(userId, DateOnly.FromDateTime(now), cancellationToken);
        if (!built.Report.Passed)
        {
            // Fail closed: nothing is sent and nothing is recorded as consented.
            return new TipsResult(TipsOutcome.PrivacyBlocked);
        }

        var payloadJson = PayloadPrivacyValidator.Serialize(built.Payload);
        var (analysis, modelName) = await AskModelAsync(payloadJson, built.Payload, cancellationToken);
        var source = analysis is null ? TipSource.Template : TipSource.Ai;
        var tips = analysis?.Tips ?? [];
        if (analysis is null)
        {
            modelName = null;
        }

        var row = new AiRecommendation
        {
            UserId = userId,
            PayloadSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(payloadJson))),
            PromptVersion = AiTips.PromptVersion,
            Source = source,
            Model = modelName,
            TipsJson = JsonSerializer.Serialize(
                new StoredAnalysis(analysis?.Summary, tips), JsonSerializerOptions.Web),
            CreatedAt = now,
        };
        db.AiRecommendations.Add(row);
        await db.SaveChangesAsync(cancellationToken);

        return new TipsResult(TipsOutcome.Generated, new AiTipsResponse(
            SourceName(source, tips.Count),
            modelName,
            analysis?.Summary,
            tips,
            AiTips.DataGaps(built.Payload),
            row.CreatedAt));
    }

    /// <summary>
    /// The caller's newest stored recommendation, or null if they have none. Read only: nothing is sent to the
    /// model. Data gaps are not stored, so they are worked out from today's payload.
    /// </summary>
    public async Task<AiTipsResponse?> LatestAsync(Guid userId, DateTime now, CancellationToken cancellationToken)
    {
        var row = await db.AiRecommendations
            .Where(recommendation => recommendation.UserId == userId)
            .OrderByDescending(recommendation => recommendation.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        var (summary, tips) = ReadStored(row.TipsJson);
        var built = await payloadBuilder.BuildAsync(userId, DateOnly.FromDateTime(now), cancellationToken);
        return new AiTipsResponse(
            SourceName(row.Source, tips.Count), row.Model, summary, tips, AiTips.DataGaps(built.Payload), row.CreatedAt);
    }

    private sealed record StoredAnalysis(string? Summary, IReadOnlyList<AiTip> Tips);

    /// <summary>The stored analysis. Rows from before the model wrote the analysis hold a plain list of tips.</summary>
    private static (string? Summary, IReadOnlyList<AiTip> Tips) ReadStored(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind == JsonValueKind.Array)
        {
            return (null, JsonSerializer.Deserialize<List<AiTip>>(json, JsonSerializerOptions.Web) ?? []);
        }

        var stored = JsonSerializer.Deserialize<StoredAnalysis>(json, JsonSerializerOptions.Web);
        return (stored?.Summary, stored?.Tips ?? []);
    }

    /// <summary>An empty result is "unavailable" only when nothing is stored for it; old rows keep their label.</summary>
    private static string SourceName(TipSource source, int tipCount) => source switch
    {
        TipSource.Ai => AiTips.SourceAi,
        TipSource.Mixed => "mixed",
        _ => tipCount == 0 ? AiTips.SourceUnavailable : "template",
    };

    /// <summary>
    /// The model's checked analysis and its name, or null and null when there is nothing to analyse yet, the model
    /// is off or failed, or nothing it wrote passed the check.
    /// </summary>
    private async Task<(AiAnalysis? Analysis, string? Model)> AskModelAsync(
        string payloadJson,
        AiPayload payload,
        CancellationToken cancellationToken)
    {
        if (payload.Coverage.MonthsComplete == 0 || !model.IsConfigured)
        {
            return (null, null);
        }

        try
        {
            // Only the payload (already checked) leaves the API.
            var reply = await model.CompleteAsync(AiTips.SystemPrompt, payloadJson, cancellationToken);
            var analysis = AiTips.Validate(reply.Content, AiTips.AllowedNumbers(payload));
            if (analysis is null)
            {
                logger.LogWarning("AI analysis reply from {Model} did not pass the output check.", reply.Model);
            }

            return analysis is null ? (null, null) : (analysis, reply.Model);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested
            && exception is AdvisorModelException or HttpRequestException or TaskCanceledException)
        {
            // TaskCanceledException here is the HttpClient timeout, not the caller leaving.
            logger.LogWarning("AI analysis call failed ({Reason}).", exception.GetType().Name);
        }

        return (null, null);
    }
}
