using System.Globalization;

namespace backend.Services;

/// <summary>
/// The commit this build came from, set by CI as image environment variables (<c>Build__Commit</c>,
/// <c>Build__CommittedAt</c>). Both empty when run locally. Not secrets: the repository is public.
/// </summary>
public sealed class BuildOptions
{
    public const string SectionName = "Build";
    public const string Dev = "dev";

    /// <summary>Full commit SHA.</summary>
    public string Commit { get; set; } = "";

    /// <summary>Commit time as ISO 8601 with an offset, for example 2026-12-02T20:23:13-06:00.</summary>
    public string CommittedAt { get; set; } = "";

    public static bool IsValidTime(string value) =>
        value.Length == 0
        || DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
}
