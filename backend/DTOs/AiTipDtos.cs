namespace backend.DTOs;

/// <summary>
/// Pressing "Generate tips" is the consent to send the previewed payload. The flag makes that explicit, so a
/// stray request with no body never sends anything.
/// </summary>
public sealed record GenerateTipsRequest(bool Consent);

/// <summary>One insight the model wrote. <c>Id</c> only keys the list ("insight-1"); it is not a rule.</summary>
public sealed record AiTip(string Id, string Title, string Text);

/// <summary>
/// <c>Source</c> is "ai" when the model's checked analysis is shown and "unavailable" when there is none (no complete
/// month yet, the model was off or down, or nothing it wrote passed the check). Older stored results can also say
/// "template" or "mixed"; they hold standard wording from before the model wrote the analysis. <c>Model</c> is
/// null unless the source is "ai".
/// </summary>
public sealed record AiTipsResponse(
    string Source,
    string? Model,
    string? Summary,
    IReadOnlyList<AiTip> Tips,
    IReadOnlyList<string> DataGaps,
    DateTime CreatedAt);
