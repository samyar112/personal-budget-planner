namespace backend.Models;

/// <summary>
/// One blog post for public visitors. The daily pipeline submits several drafts as one batch; an admin publishes
/// one and the rest of the batch is rejected. Rejected rows are kept so the pipeline can avoid repeating a topic.
/// Not user data: nothing here belongs to an account or touches the ledger.
/// </summary>
public class BlogPost
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Lower-case words joined by hyphens. Unique across every status, so a URL never changes meaning.</summary>
    public required string Slug { get; set; }

    public required string Title { get; set; }
    public required string Summary { get; set; }

    /// <summary>Stored as Markdown, never HTML. The page escapes any raw HTML when it renders.</summary>
    public required string BodyMarkdown { get; set; }

    public List<BlogSource> Sources { get; set; } = [];

    /// <summary>The reviewer agent's notes, shown to the admin when choosing. Never public.</summary>
    public string? ReviewNotes { get; set; }

    /// <summary>The drafts submitted together in one pipeline call. Publishing one rejects the others.</summary>
    public Guid BatchId { get; set; }

    public BlogPostStatus Status { get; set; } = BlogPostStatus.Draft;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PublishedAt { get; set; }
}

/// <summary>A cited source. Every fact in a post should trace to one of these.</summary>
public class BlogSource
{
    public required string Title { get; set; }
    public required string Url { get; set; }
}

/// <summary>Stored as its name.</summary>
public enum BlogPostStatus
{
    Draft,
    Published,
    Rejected,
}
