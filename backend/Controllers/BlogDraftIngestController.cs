using backend.Data;
using backend.DTOs;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace backend.Controllers;

/// <summary>
/// Where the daily blog pipeline drops its draft options. No session: the <c>X-Blog-Ingest-Key</c> header, checked
/// by <see cref="BlogIngestKeyFilter"/>, is the authentication, and this controller is all it opens: posting drafts
/// and reading the list of used topics. Kept apart from
/// <see cref="AdminBlogController"/> so the key can never reach an admin action by sharing its controller.
/// </summary>
[ApiController]
[Route("api/admin/blog/drafts")]
[AllowAnonymous]
[TypeFilter<BlogIngestKeyFilter>]
public sealed class BlogDraftIngestController(AppDbContext db) : ControllerBase
{
    /// <summary>
    /// Every post's slug, title and status, so the pipeline can avoid topics already published, drafted or rejected.
    /// Same key rules as the POST: 404 when no key is configured, 401 for a missing or wrong key.
    /// </summary>
    [HttpGet("topics")]
    [ProducesResponseType<BlogTopicListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BlogTopicListResponse>> Topics(CancellationToken cancellationToken)
    {
        var posts = await db.BlogPosts
            .AsNoTracking()
            .OrderByDescending(post => post.CreatedAt)
            .ThenBy(post => post.Id)
            .Select(post => new { post.Slug, post.Title, post.Status })
            .ToListAsync(cancellationToken);

        return Ok(new BlogTopicListResponse(
            posts.Select(post => new BlogTopicDto(post.Slug, post.Title, post.Status.ToString())).ToList()));
    }

    /// <summary>
    /// Saves 3–5 drafts as one batch, all or none. 404 when no key is configured, 401 for a missing or wrong key,
    /// 400 when any draft breaks a rule (including a slug already used by any post).
    /// </summary>
    [HttpPost]
    [ProducesResponseType<CreateBlogDraftsResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CreateBlogDraftsResponse>> Create(
        CreateBlogDraftsRequest request, CancellationToken cancellationToken)
    {
        var slugs = request.Drafts.Select(draft => draft?.Slug).OfType<string>().ToList();
        var taken = (await db.BlogPosts
                .AsNoTracking()
                .Where(post => slugs.Contains(post.Slug))
                .Select(post => post.Slug)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var (key, message) in BlogValidation.Validate(request, taken))
        {
            ModelState.AddModelError(key, message);
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var batchId = Guid.NewGuid();
        var posts = request.Drafts.Select(draft => new BlogPost
            {
                Slug = draft.Slug,
                Title = draft.Title.Trim(),
                Summary = draft.Summary.Trim(),
                BodyMarkdown = draft.BodyMarkdown,
                Sources = draft.Sources
                    .Select(source => new BlogSource { Title = source.Title.Trim(), Url = source.Url })
                    .ToList(),
                ReviewNotes = string.IsNullOrWhiteSpace(draft.ReviewNotes) ? null : draft.ReviewNotes.Trim(),
                BatchId = batchId,
            })
            .ToList();

        // One SaveChanges is one transaction: the batch lands whole. A slug race with another batch hits the
        // unique index and fails the whole call.
        db.BlogPosts.AddRange(posts);
        await db.SaveChangesAsync(cancellationToken);

        return StatusCode(
            StatusCodes.Status201Created,
            new CreateBlogDraftsResponse(batchId, posts.Select(post => post.Id).ToList()));
    }
}
