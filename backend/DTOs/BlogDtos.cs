namespace backend.DTOs;

/// <summary>A cited source. Only https links are accepted, since the page links to them.</summary>
public sealed record BlogSourceDto(string Title, string Url);

/// <summary>One post in the public list. The body is left out to keep the list small.</summary>
public sealed record BlogPostSummaryDto(string Slug, string Title, string Summary, DateTime PublishedAt);

/// <summary>Published posts, newest first.</summary>
public sealed record BlogPostListResponse(
    IReadOnlyList<BlogPostSummaryDto> Items,
    int Page,
    int PageSize,
    int Total);

/// <summary>One published post. The body is Markdown; the page escapes any raw HTML in it.</summary>
public sealed record BlogPostResponse(
    string Slug,
    string Title,
    string Summary,
    string BodyMarkdown,
    IReadOnlyList<BlogSourceDto> Sources,
    DateTime PublishedAt);

/// <summary>One draft from the pipeline. <c>ReviewNotes</c> is the reviewer agent's verdict for the admin.</summary>
public sealed record BlogDraftRequest(
    string Slug,
    string Title,
    string Summary,
    string BodyMarkdown,
    IReadOnlyList<BlogSourceDto> Sources,
    string? ReviewNotes);

/// <summary>The day's options, saved together or not at all, so a day never has only some of them.</summary>
public sealed record CreateBlogDraftsRequest(IReadOnlyList<BlogDraftRequest> Drafts);

/// <summary>What the pipeline gets back: ids only. The key cannot read posts, only their topics.</summary>
public sealed record CreateBlogDraftsResponse(Guid BatchId, IReadOnlyList<Guid> DraftIds);

/// <summary>A draft as the admin sees it when choosing, with the reviewer's notes. Never public.</summary>
public sealed record AdminBlogDraftDto(
    Guid Id,
    Guid BatchId,
    string Slug,
    string Title,
    string Summary,
    string BodyMarkdown,
    IReadOnlyList<BlogSourceDto> Sources,
    string? ReviewNotes,
    DateTime CreatedAt);

/// <summary>Drafts awaiting a decision, newest batch first. The page groups them by <c>BatchId</c>.</summary>
public sealed record AdminBlogDraftListResponse(
    IReadOnlyList<AdminBlogDraftDto> Items,
    int Page,
    int PageSize,
    int Total);

/// <summary>A live post in the admin's list, enough to recognise it and take it down.</summary>
public sealed record AdminPublishedPostDto(Guid Id, string Slug, string Title, DateTime PublishedAt);

/// <summary>Live posts, newest first.</summary>
public sealed record AdminPublishedPostListResponse(
    IReadOnlyList<AdminPublishedPostDto> Items,
    int Page,
    int PageSize,
    int Total);

/// <summary>
/// A post's topic for the pipeline: enough to avoid repeating it. Status is a name (Draft, Published, Rejected).
/// No body, summary or reviewer notes, so the key can read titles but not posts.
/// </summary>
public sealed record BlogTopicDto(string Slug, string Title, string Status);

/// <summary>Every post in every status, newest first. Unpaged: one batch a day keeps it small.</summary>
public sealed record BlogTopicListResponse(IReadOnlyList<BlogTopicDto> Items);
