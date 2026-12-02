using System.Text.RegularExpressions;
using backend.DTOs;

namespace backend.Services;

/// <summary>
/// Rules for drafts from the pipeline. The pipeline is an AI agent, so nothing it sends is trusted: every field is
/// bounded, links must be https, and slugs must be URL-safe and new.
/// </summary>
public static partial class BlogValidation
{
    public const int MinDrafts = 3;
    public const int MaxDrafts = 5;
    public const int MaxSlugLength = 120;
    public const int MaxTitleLength = 200;
    public const int MaxSummaryLength = 500;
    public const int MaxBodyLength = 40_000;
    public const int MaxReviewNotesLength = 4_000;
    public const int MinSources = 1;
    public const int MaxSources = 10;
    public const int MaxSourceTitleLength = 300;
    public const int MaxSourceUrlLength = 2_000;

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex SlugPattern();

    /// <summary>
    /// Field errors keyed like model-state entries (<c>Drafts[1].Slug</c>). <paramref name="takenSlugs"/> are slugs
    /// already stored, in any status.
    /// </summary>
    public static Dictionary<string, string> Validate(CreateBlogDraftsRequest request, IReadOnlySet<string> takenSlugs)
    {
        var errors = new Dictionary<string, string>();
        var drafts = request.Drafts ?? [];

        if (drafts.Count is < MinDrafts or > MaxDrafts)
        {
            errors["Drafts"] = $"Send {MinDrafts} to {MaxDrafts} drafts.";
            return errors;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < drafts.Count; index++)
        {
            var draft = drafts[index];
            var prefix = $"Drafts[{index}]";
            if (draft is null)
            {
                errors[prefix] = "A draft is missing.";
                continue;
            }

            if (string.IsNullOrEmpty(draft.Slug) || draft.Slug.Length > MaxSlugLength || !SlugPattern().IsMatch(draft.Slug))
            {
                errors[$"{prefix}.Slug"] = $"Use lower-case words joined by hyphens, at most {MaxSlugLength} characters.";
            }
            else if (!seen.Add(draft.Slug))
            {
                errors[$"{prefix}.Slug"] = "Each draft needs its own slug.";
            }
            else if (takenSlugs.Contains(draft.Slug))
            {
                errors[$"{prefix}.Slug"] = "This slug is already used by another post.";
            }

            CheckText(errors, $"{prefix}.Title", draft.Title, MaxTitleLength);
            CheckText(errors, $"{prefix}.Summary", draft.Summary, MaxSummaryLength);
            CheckText(errors, $"{prefix}.BodyMarkdown", draft.BodyMarkdown, MaxBodyLength);

            if (draft.ReviewNotes is { Length: > MaxReviewNotesLength })
            {
                errors[$"{prefix}.ReviewNotes"] = $"At most {MaxReviewNotesLength} characters.";
            }

            var sources = draft.Sources ?? [];
            if (sources.Count is < MinSources or > MaxSources)
            {
                errors[$"{prefix}.Sources"] = $"Cite {MinSources} to {MaxSources} sources.";
                continue;
            }

            for (var sourceIndex = 0; sourceIndex < sources.Count; sourceIndex++)
            {
                var source = sources[sourceIndex];
                var sourcePrefix = $"{prefix}.Sources[{sourceIndex}]";
                CheckText(errors, $"{sourcePrefix}.Title", source?.Title, MaxSourceTitleLength);
                if (!IsHttpsUrl(source?.Url))
                {
                    errors[$"{sourcePrefix}.Url"] = $"Must be an https link, at most {MaxSourceUrlLength} characters.";
                }
            }
        }

        return errors;
    }

    private static void CheckText(Dictionary<string, string> errors, string key, string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
        {
            errors[key] = $"Required, at most {maxLength} characters.";
        }
    }

    private static bool IsHttpsUrl(string? value) =>
        value is { Length: > 0 and <= MaxSourceUrlLength }
        && Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps;
}
