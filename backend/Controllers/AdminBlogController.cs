using backend.Data;
using backend.DTOs;
using backend.Extensions;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace backend.Controllers;

/// <summary>
/// The admin's side of the blog: read the pipeline's drafts and choose which one goes live. Nothing is published
/// without an admin doing it here.
/// </summary>
[ApiController]
[Route("api/admin/blog")]
[Authorize(Policy = AdminExtensions.AdminPolicy)]
[AllowWithoutSubscription] // Admin-only, and admins have no trial: the gate could never apply.
public sealed class AdminBlogController(AppDbContext db) : ControllerBase
{
    private const int MaxPageSize = 100;

    /// <summary>Drafts awaiting a decision, newest batch first, with full bodies and the reviewer's notes.</summary>
    [HttpGet("drafts")]
    [ProducesResponseType<AdminBlogDraftListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AdminBlogDraftListResponse>> ListDrafts(
        CancellationToken cancellationToken,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 30)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = db.BlogPosts.AsNoTracking().Where(post => post.Status == BlogPostStatus.Draft);
        var total = await query.CountAsync(cancellationToken);
        var posts = await query
            .OrderByDescending(post => post.CreatedAt)
            .ThenBy(post => post.BatchId)
            .ThenBy(post => post.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = posts
            .Select(post => new AdminBlogDraftDto(
                post.Id, post.BatchId, post.Slug, post.Title, post.Summary, post.BodyMarkdown,
                post.Sources.Select(source => new BlogSourceDto(source.Title, source.Url)).ToList(),
                post.ReviewNotes, post.CreatedAt))
            .ToList();

        return Ok(new AdminBlogDraftListResponse(items, page, pageSize, total));
    }

    /// <summary>Live posts, newest first, so a bad one can be found and taken down.</summary>
    [HttpGet("published")]
    [ProducesResponseType<AdminPublishedPostListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AdminPublishedPostListResponse>> ListPublished(
        CancellationToken cancellationToken,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 30)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = db.BlogPosts.AsNoTracking().Where(post => post.Status == BlogPostStatus.Published);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(post => post.PublishedAt)
            .ThenBy(post => post.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(post => new AdminPublishedPostDto(post.Id, post.Slug, post.Title, post.PublishedAt!.Value))
            .ToListAsync(cancellationToken);

        return Ok(new AdminPublishedPostListResponse(items, page, pageSize, total));
    }

    /// <summary>
    /// Puts a draft live and rejects the other drafts in its batch. 409 if it is not a draft, or if another post
    /// from the same batch is already live: one post per batch.
    /// </summary>
    [HttpPost("{id:guid}/publish")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Publish(Guid id, CancellationToken cancellationToken)
    {
        var post = await db.BlogPosts.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (post is null)
        {
            return NotFound();
        }

        if (post.Status != BlogPostStatus.Draft)
        {
            return Conflict(new { message = "Only a draft can be published." });
        }

        var batch = await db.BlogPosts
            .Where(candidate => candidate.BatchId == post.BatchId && candidate.Id != post.Id)
            .ToListAsync(cancellationToken);
        if (batch.Any(sibling => sibling.Status == BlogPostStatus.Published))
        {
            return Conflict(new { message = "A post from this batch is already published." });
        }

        post.Status = BlogPostStatus.Published;
        post.PublishedAt = DateTime.UtcNow;
        foreach (var sibling in batch.Where(sibling => sibling.Status == BlogPostStatus.Draft))
        {
            sibling.Status = BlogPostStatus.Rejected;
        }

        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>Rejects one draft and leaves the rest of its batch to choose from. 409 if it is not a draft.</summary>
    [HttpPost("{id:guid}/reject")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Reject(Guid id, CancellationToken cancellationToken)
    {
        var post = await db.BlogPosts.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (post is null)
        {
            return NotFound();
        }

        if (post.Status != BlogPostStatus.Draft)
        {
            return Conflict(new { message = "Only a draft can be rejected." });
        }

        post.Status = BlogPostStatus.Rejected;
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Takes a live post down. It becomes Rejected, not Draft: the slug stays reserved, so an old link never
    /// shows a different post, and the pipeline sees the topic as used. 409 if the post is not live.
    /// </summary>
    [HttpPost("{id:guid}/unpublish")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Unpublish(Guid id, CancellationToken cancellationToken)
    {
        var post = await db.BlogPosts.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (post is null)
        {
            return NotFound();
        }

        if (post.Status != BlogPostStatus.Published)
        {
            return Conflict(new { message = "Only a published post can be unpublished." });
        }

        post.Status = BlogPostStatus.Rejected;
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
