using backend.Data;
using backend.DTOs;
using backend.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace backend.Controllers;

/// <summary>
/// The public blog. Open to anyone, signed in or not, and returns published posts only: drafts and rejected
/// posts answer 404 exactly like a slug that never existed.
/// </summary>
[ApiController]
[Route("api/blog")]
[AllowAnonymous]
public sealed class BlogController(AppDbContext db) : ControllerBase
{
    private const int MaxPageSize = 50;

    /// <summary>Published posts, newest first, without their bodies.</summary>
    [HttpGet]
    [ProducesResponseType<BlogPostListResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<BlogPostListResponse>> List(
        CancellationToken cancellationToken,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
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
            .Select(post => new BlogPostSummaryDto(post.Slug, post.Title, post.Summary, post.PublishedAt!.Value))
            .ToListAsync(cancellationToken);

        return Ok(new BlogPostListResponse(items, page, pageSize, total));
    }

    /// <summary>One published post by slug. 404 for drafts, rejected posts and unknown slugs alike.</summary>
    [HttpGet("{slug}")]
    [ProducesResponseType<BlogPostResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BlogPostResponse>> Get(string slug, CancellationToken cancellationToken)
    {
        var post = await db.BlogPosts
            .AsNoTracking()
            .SingleOrDefaultAsync(
                candidate => candidate.Slug == slug && candidate.Status == BlogPostStatus.Published,
                cancellationToken);
        if (post is null)
        {
            return NotFound();
        }

        return Ok(new BlogPostResponse(
            post.Slug,
            post.Title,
            post.Summary,
            post.BodyMarkdown,
            post.Sources.Select(source => new BlogSourceDto(source.Title, source.Url)).ToList(),
            post.PublishedAt!.Value));
    }
}
