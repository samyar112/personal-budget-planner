namespace backend.Services;

/// <summary>
/// The daily blog pipeline's key (BlogIngest__ApiKey in the environment). It can only submit drafts: it cannot
/// publish, list or read, so a leaked key at worst queues drafts an admin never approves. Rotate by changing it here
/// and in the pipeline's secrets, then restarting the API.
/// </summary>
public sealed class BlogIngestOptions
{
    public const string SectionName = "BlogIngest";
    public const int MinKeyLength = 32;

    /// <summary>Optional. Empty switches the draft endpoint off (404), so dev needs no setup.</summary>
    public string ApiKey { get; set; } = "";

    public bool IsConfigured => ApiKey.Length > 0;
}
