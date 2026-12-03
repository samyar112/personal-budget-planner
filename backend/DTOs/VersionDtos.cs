namespace backend.DTOs;

/// <summary>
/// Which build is running. <c>Version</c> is the commit time in UTC as <c>yyyy.MM.dd.HHmm</c>, so it rises with
/// every merge and is the same for every build of one commit; <c>dev</c> when run without build values.
/// </summary>
public sealed record VersionResponse(string Version, string Commit, DateTimeOffset? CommittedAt);
