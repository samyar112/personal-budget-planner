using System.Net;
using System.Net.Http.Json;
using backend.Data;
using backend.DTOs;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests;

/*
 * Test cases:
 * 1. The public list, without a session, returns only published posts, newest first, with no body.
 * 2. A published post is readable by slug with its sources; draft, rejected and unknown slugs are all 404.
 * 3. Ingest with no key configured returns 404 and saves nothing.
 * 4. Ingest without the key, or with a wrong one, returns 401 and saves nothing, even with a malformed body.
 * 5. Ingest of 3 valid drafts returns 201 and stores them as drafts in one batch, with sources and notes.
 * 6. Fewer than 3 drafts is 400 and saves nothing.
 * 7. One bad draft (http source) rejects the whole batch: 400 and nothing saved.
 * 8. A slug already used by any post, even a rejected one, is 400; so are two drafts sharing a slug.
 * 9. The ingest key opens nothing else: every admin blog action is 401 with it, and nothing changes.
 * 10. A regular user gets 403 from every admin blog action, and nothing changes.
 * 11. An admin lists drafts with bodies and reviewer notes; published and rejected posts are not listed.
 * 12. Publishing makes the post public, rejects the rest of its batch, and leaves other batches alone.
 * 13. Publishing a post that is not a draft, or when its batch already has a published post, is 409.
 * 14. Rejecting one draft leaves the rest of its batch as drafts; rejecting a non-draft is 409.
 * 15. Publishing or rejecting an unknown id is 404.
 * 16. A key shorter than 32 characters stops the app at startup.
 * 17. An admin lists published posts only, newest first.
 * 18. Unpublishing takes a live post off the public site and keeps it as rejected, so its slug stays reserved.
 * 19. Unpublishing a post that is not live is 409; an unknown id is 404.
 * 20. With the key, topics lists every post in every status (slug, title, status), with no body or notes.
 * 21. Topics is 401 without the key or with a wrong one, and 404 when no key is configured.
 */
public sealed class BlogEndpointTests : IClassFixture<BlogWebApplicationFactory>
{
    private const string Password = "Password1!";

    private readonly BlogWebApplicationFactory _factory;

    public BlogEndpointTests(BlogWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task List_WithoutSession_ReturnsOnlyPublishedPosts_NewestFirst()
    {
        var batch = Guid.NewGuid();
        var older = await SeedPostAsync(_factory, BlogPostStatus.Published, batch, publishedAt: DateTime.UtcNow.AddDays(-2));
        var newer = await SeedPostAsync(_factory, BlogPostStatus.Published, Guid.NewGuid(), publishedAt: DateTime.UtcNow.AddDays(-1));
        var draft = await SeedPostAsync(_factory, BlogPostStatus.Draft, batch);
        var rejected = await SeedPostAsync(_factory, BlogPostStatus.Rejected, batch);

        var response = await _factory.CreateClient().GetAsync("/api/blog?pageSize=50");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("bodyMarkdown", body);
        var list = await response.Content.ReadFromJsonAsync<BlogPostListResponse>();
        var slugs = list!.Items.Select(item => item.Slug).ToList();
        Assert.True(slugs.IndexOf(newer.Slug) < slugs.IndexOf(older.Slug));
        Assert.DoesNotContain(draft.Slug, slugs);
        Assert.DoesNotContain(rejected.Slug, slugs);
    }

    [Fact]
    public async Task Get_ReturnsPublishedPost_AndHidesEverythingElse()
    {
        var published = await SeedPostAsync(_factory, BlogPostStatus.Published, Guid.NewGuid(), publishedAt: DateTime.UtcNow);
        var draft = await SeedPostAsync(_factory, BlogPostStatus.Draft, Guid.NewGuid());
        var rejected = await SeedPostAsync(_factory, BlogPostStatus.Rejected, Guid.NewGuid());
        var client = _factory.CreateClient();

        var ok = await client.GetAsync($"/api/blog/{published.Slug}");
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var post = await ok.Content.ReadFromJsonAsync<BlogPostResponse>();
        Assert.Equal(published.Title, post!.Title);
        Assert.Equal("https://example.com/source", Assert.Single(post.Sources).Url);
        Assert.DoesNotContain("reviewNotes", await ok.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/blog/{draft.Slug}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/blog/{rejected.Slug}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/blog/no-such-{Guid.NewGuid():N}")).StatusCode);
    }

    [Fact]
    public async Task Ingest_WithNoKeyConfigured_ReturnsNotFound()
    {
        await using var factory = new AuthWebApplicationFactory();
        var request = ValidRequest();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(BlogIngestKeyFilter.KeyHeader, BlogWebApplicationFactory.IngestKey);

        var response = await client.PostAsJsonAsync("/api/admin/blog/drafts", request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, await CountAsync(factory, request));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-key-wrong-key-wrong-key-wrong-key")]
    public async Task Ingest_WithoutTheRightKey_ReturnsUnauthorized(string? key)
    {
        var request = ValidRequest();

        var valid = await IngestAsync(request, key);
        var malformed = await IngestAsync(new { drafts = "not a list" }, key);

        Assert.Equal(HttpStatusCode.Unauthorized, valid.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, malformed.StatusCode);
        Assert.Equal(0, await CountAsync(_factory, request));
    }

    [Fact]
    public async Task Ingest_ThreeValidDrafts_StoresOneBatchOfDrafts()
    {
        var request = ValidRequest();

        var response = await IngestAsync(request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<CreateBlogDraftsResponse>();
        Assert.Equal(3, created!.DraftIds.Count);

        var stored = await PostsAsync(_factory, created.DraftIds);
        Assert.Equal(3, stored.Count);
        Assert.All(stored, post =>
        {
            Assert.Equal(BlogPostStatus.Draft, post.Status);
            Assert.Equal(created.BatchId, post.BatchId);
            Assert.Null(post.PublishedAt);
            Assert.Equal("Every figure matches its source.", post.ReviewNotes);
            Assert.Equal("https://example.com/source", Assert.Single(post.Sources).Url);
        });
    }

    [Fact]
    public async Task Ingest_FewerThanThreeDrafts_IsRejected()
    {
        var request = new CreateBlogDraftsRequest(ValidRequest().Drafts.Take(2).ToList());

        var response = await IngestAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await CountAsync(_factory, request));
    }

    [Fact]
    public async Task Ingest_OneBadDraft_SavesNoneOfTheBatch()
    {
        var drafts = ValidRequest().Drafts.ToList();
        drafts[2] = drafts[2] with { Sources = [new BlogSourceDto("Plain http", "http://example.com/insecure")] };
        var request = new CreateBlogDraftsRequest(drafts);

        var response = await IngestAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Drafts[2].Sources[0].Url", await response.Content.ReadAsStringAsync());
        Assert.Equal(0, await CountAsync(_factory, request));
    }

    [Fact]
    public async Task Ingest_SlugAlreadyUsedOrRepeated_IsRejected()
    {
        var rejected = await SeedPostAsync(_factory, BlogPostStatus.Rejected, Guid.NewGuid());
        var reused = ValidRequest().Drafts.ToList();
        reused[0] = reused[0] with { Slug = rejected.Slug };
        var repeated = ValidRequest().Drafts.ToList();
        repeated[1] = repeated[1] with { Slug = repeated[0].Slug };

        var reusedResponse = await IngestAsync(new CreateBlogDraftsRequest(reused));
        var repeatedResponse = await IngestAsync(new CreateBlogDraftsRequest(repeated));

        Assert.Equal(HttpStatusCode.BadRequest, reusedResponse.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, repeatedResponse.StatusCode);
        Assert.Equal(0, await CountAsync(_factory, new CreateBlogDraftsRequest(reused.Skip(1).ToList())));
        Assert.Equal(0, await CountAsync(_factory, new CreateBlogDraftsRequest(repeated)));
    }

    [Fact]
    public async Task IngestKey_OpensNoAdminAction()
    {
        var draft = await SeedPostAsync(_factory, BlogPostStatus.Draft, Guid.NewGuid());
        var live = await SeedPostAsync(_factory, BlogPostStatus.Published, Guid.NewGuid(), publishedAt: DateTime.UtcNow);
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(BlogIngestKeyFilter.KeyHeader, BlogWebApplicationFactory.IngestKey);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/blog/drafts")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/api/admin/blog/{draft.Id}/publish", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/api/admin/blog/{draft.Id}/reject", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/blog/published")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/api/admin/blog/{live.Id}/unpublish", null)).StatusCode);
        Assert.Equal(BlogPostStatus.Draft, (await PostsAsync(_factory, [draft.Id])).Single().Status);
        Assert.Equal(BlogPostStatus.Published, (await PostsAsync(_factory, [live.Id])).Single().Status);
    }

    [Fact]
    public async Task AdminActions_ForRegularUser_ReturnForbiddenAndChangeNothing()
    {
        var draft = await SeedPostAsync(_factory, BlogPostStatus.Draft, Guid.NewGuid());
        var live = await SeedPostAsync(_factory, BlogPostStatus.Published, Guid.NewGuid(), publishedAt: DateTime.UtcNow);
        var client = await SignedInAsync(_factory, await SeedUserAsync(_factory, UserRole.User));

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/blog/drafts")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/admin/blog/{draft.Id}/publish", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/admin/blog/{draft.Id}/reject", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/blog/published")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/admin/blog/{live.Id}/unpublish", null)).StatusCode);
        Assert.Equal(BlogPostStatus.Draft, (await PostsAsync(_factory, [draft.Id])).Single().Status);
        Assert.Equal(BlogPostStatus.Published, (await PostsAsync(_factory, [live.Id])).Single().Status);
    }

    [Fact]
    public async Task ListDrafts_ForAdmin_ShowsDraftsWithNotes_AndNothingElse()
    {
        var batch = Guid.NewGuid();
        var draft = await SeedPostAsync(_factory, BlogPostStatus.Draft, batch);
        var published = await SeedPostAsync(_factory, BlogPostStatus.Published, batch, publishedAt: DateTime.UtcNow);
        var rejected = await SeedPostAsync(_factory, BlogPostStatus.Rejected, batch);
        var client = await SignedInAsync(_factory, await SeedUserAsync(_factory, UserRole.Admin));

        var response = await client.GetAsync("/api/admin/blog/drafts?pageSize=100");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var list = await response.Content.ReadFromJsonAsync<AdminBlogDraftListResponse>();
        var item = Assert.Single(list!.Items, candidate => candidate.Id == draft.Id);
        Assert.Equal(draft.BodyMarkdown, item.BodyMarkdown);
        Assert.Equal(draft.ReviewNotes, item.ReviewNotes);
        Assert.DoesNotContain(list.Items, candidate => candidate.Id == published.Id || candidate.Id == rejected.Id);
    }

    [Fact]
    public async Task Publish_MakesPostPublic_AndRejectsTheRestOfItsBatchOnly()
    {
        var batch = Guid.NewGuid();
        var chosen = await SeedPostAsync(_factory, BlogPostStatus.Draft, batch);
        var sibling = await SeedPostAsync(_factory, BlogPostStatus.Draft, batch);
        var otherBatch = await SeedPostAsync(_factory, BlogPostStatus.Draft, Guid.NewGuid());
        var client = await SignedInAsync(_factory, await SeedUserAsync(_factory, UserRole.Admin));

        var response = await client.PostAsync($"/api/admin/blog/{chosen.Id}/publish", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var posts = (await PostsAsync(_factory, [chosen.Id, sibling.Id, otherBatch.Id])).ToDictionary(post => post.Id);
        Assert.Equal(BlogPostStatus.Published, posts[chosen.Id].Status);
        Assert.NotNull(posts[chosen.Id].PublishedAt);
        Assert.Equal(BlogPostStatus.Rejected, posts[sibling.Id].Status);
        Assert.Equal(BlogPostStatus.Draft, posts[otherBatch.Id].Status);
        Assert.Equal(HttpStatusCode.OK, (await _factory.CreateClient().GetAsync($"/api/blog/{chosen.Slug}")).StatusCode);
    }

    [Fact]
    public async Task Publish_NonDraftOrSecondInBatch_IsConflict()
    {
        var batch = Guid.NewGuid();
        var live = await SeedPostAsync(_factory, BlogPostStatus.Published, batch, publishedAt: DateTime.UtcNow);
        var lateDraft = await SeedPostAsync(_factory, BlogPostStatus.Draft, batch);
        var rejected = await SeedPostAsync(_factory, BlogPostStatus.Rejected, Guid.NewGuid());
        var client = await SignedInAsync(_factory, await SeedUserAsync(_factory, UserRole.Admin));

        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/admin/blog/{live.Id}/publish", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/admin/blog/{rejected.Id}/publish", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/admin/blog/{lateDraft.Id}/publish", null)).StatusCode);
        Assert.Equal(BlogPostStatus.Draft, (await PostsAsync(_factory, [lateDraft.Id])).Single().Status);
    }

    [Fact]
    public async Task Reject_OneDraft_LeavesItsBatchToChooseFrom()
    {
        var batch = Guid.NewGuid();
        var dropped = await SeedPostAsync(_factory, BlogPostStatus.Draft, batch);
        var kept = await SeedPostAsync(_factory, BlogPostStatus.Draft, batch);
        var client = await SignedInAsync(_factory, await SeedUserAsync(_factory, UserRole.Admin));

        var response = await client.PostAsync($"/api/admin/blog/{dropped.Id}/reject", null);
        var again = await client.PostAsync($"/api/admin/blog/{dropped.Id}/reject", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        var posts = (await PostsAsync(_factory, [dropped.Id, kept.Id])).ToDictionary(post => post.Id);
        Assert.Equal(BlogPostStatus.Rejected, posts[dropped.Id].Status);
        Assert.Equal(BlogPostStatus.Draft, posts[kept.Id].Status);
    }

    [Fact]
    public async Task PublishOrReject_UnknownId_ReturnsNotFound()
    {
        var client = await SignedInAsync(_factory, await SeedUserAsync(_factory, UserRole.Admin));

        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/admin/blog/{Guid.NewGuid()}/publish", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/admin/blog/{Guid.NewGuid()}/reject", null)).StatusCode);
    }

    [Fact]
    public async Task ShortIngestKey_FailsAtStartup()
    {
        await using var factory = new ShortKeyBlogWebApplicationFactory();

        Assert.ThrowsAny<Exception>(() => factory.CreateClient());
    }

    [Fact]
    public async Task ListPublished_ForAdmin_ShowsLivePostsOnly_NewestFirst()
    {
        var batch = Guid.NewGuid();
        var older = await SeedPostAsync(_factory, BlogPostStatus.Published, Guid.NewGuid(), publishedAt: DateTime.UtcNow.AddDays(-3));
        var newer = await SeedPostAsync(_factory, BlogPostStatus.Published, batch, publishedAt: DateTime.UtcNow.AddDays(-1));
        var draft = await SeedPostAsync(_factory, BlogPostStatus.Draft, batch);
        var rejected = await SeedPostAsync(_factory, BlogPostStatus.Rejected, batch);
        var client = await SignedInAsync(_factory, await SeedUserAsync(_factory, UserRole.Admin));

        var response = await client.GetAsync("/api/admin/blog/published?pageSize=100");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var ids = (await response.Content.ReadFromJsonAsync<AdminPublishedPostListResponse>())!.Items
            .Select(item => item.Id).ToList();
        Assert.True(ids.IndexOf(newer.Id) >= 0 && ids.IndexOf(newer.Id) < ids.IndexOf(older.Id));
        Assert.DoesNotContain(draft.Id, ids);
        Assert.DoesNotContain(rejected.Id, ids);
    }

    [Fact]
    public async Task Unpublish_TakesPostOffline_AndKeepsItsSlugReserved()
    {
        var live = await SeedPostAsync(_factory, BlogPostStatus.Published, Guid.NewGuid(), publishedAt: DateTime.UtcNow);
        var client = await SignedInAsync(_factory, await SeedUserAsync(_factory, UserRole.Admin));

        var response = await client.PostAsync($"/api/admin/blog/{live.Id}/unpublish", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(BlogPostStatus.Rejected, (await PostsAsync(_factory, [live.Id])).Single().Status);
        Assert.Equal(HttpStatusCode.NotFound, (await _factory.CreateClient().GetAsync($"/api/blog/{live.Slug}")).StatusCode);

        var reuse = ValidRequest().Drafts.ToList();
        reuse[0] = reuse[0] with { Slug = live.Slug };
        Assert.Equal(HttpStatusCode.BadRequest, (await IngestAsync(new CreateBlogDraftsRequest(reuse))).StatusCode);
    }

    [Fact]
    public async Task Unpublish_NotLiveOrUnknown_IsRefused()
    {
        var draft = await SeedPostAsync(_factory, BlogPostStatus.Draft, Guid.NewGuid());
        var client = await SignedInAsync(_factory, await SeedUserAsync(_factory, UserRole.Admin));

        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/admin/blog/{draft.Id}/unpublish", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/admin/blog/{Guid.NewGuid()}/unpublish", null)).StatusCode);
        Assert.Equal(BlogPostStatus.Draft, (await PostsAsync(_factory, [draft.Id])).Single().Status);
    }

    [Fact]
    public async Task Topics_WithKey_ListsEveryStatus_WithoutBodies()
    {
        var draft = await SeedPostAsync(_factory, BlogPostStatus.Draft, Guid.NewGuid());
        var live = await SeedPostAsync(_factory, BlogPostStatus.Published, Guid.NewGuid(), publishedAt: DateTime.UtcNow);
        var rejected = await SeedPostAsync(_factory, BlogPostStatus.Rejected, Guid.NewGuid());
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(BlogIngestKeyFilter.KeyHeader, BlogWebApplicationFactory.IngestKey);

        var response = await client.GetAsync("/api/admin/blog/drafts/topics");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("bodyMarkdown", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("reviewNotes", json, StringComparison.OrdinalIgnoreCase);
        var topics = (await response.Content.ReadFromJsonAsync<BlogTopicListResponse>())!.Items;
        Assert.Contains(topics, topic => topic.Slug == draft.Slug && topic.Status == "Draft" && topic.Title == draft.Title);
        Assert.Contains(topics, topic => topic.Slug == live.Slug && topic.Status == "Published");
        Assert.Contains(topics, topic => topic.Slug == rejected.Slug && topic.Status == "Rejected");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-key-wrong-key-wrong-key-wrong-key")]
    public async Task Topics_WithoutTheRightKey_ReturnsUnauthorized(string? key)
    {
        var client = _factory.CreateClient();
        if (key is not null)
        {
            client.DefaultRequestHeaders.Add(BlogIngestKeyFilter.KeyHeader, key);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/blog/drafts/topics")).StatusCode);
    }

    [Fact]
    public async Task Topics_WithNoKeyConfigured_ReturnsNotFound()
    {
        await using var factory = new AuthWebApplicationFactory();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(BlogIngestKeyFilter.KeyHeader, BlogWebApplicationFactory.IngestKey);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/admin/blog/drafts/topics")).StatusCode);
    }

    // --- helpers ---

    private static CreateBlogDraftsRequest ValidRequest() =>
        new(Enumerable.Range(1, 3)
            .Select(number => new BlogDraftRequest(
                $"emergency-fund-{number}-{Guid.NewGuid():N}",
                $"Building an emergency fund, take {number}",
                "Why three to six months of expenses is the usual starting point.",
                "## Start small\n\nSet aside a fixed amount each payday.",
                [new BlogSourceDto("Example source", "https://example.com/source")],
                "Every figure matches its source."))
            .ToList());

    private Task<HttpResponseMessage> IngestAsync<T>(T body, string? key = BlogWebApplicationFactory.IngestKey)
    {
        var client = _factory.CreateClient();
        if (key is not null)
        {
            client.DefaultRequestHeaders.Add(BlogIngestKeyFilter.KeyHeader, key);
        }

        return client.PostAsJsonAsync("/api/admin/blog/drafts", body);
    }

    private static async Task<int> CountAsync(AuthWebApplicationFactory factory, CreateBlogDraftsRequest request)
    {
        var slugs = request.Drafts.Select(draft => draft.Slug).ToList();
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .BlogPosts.CountAsync(post => slugs.Contains(post.Slug));
    }

    private static async Task<List<BlogPost>> PostsAsync(AuthWebApplicationFactory factory, IReadOnlyList<Guid> ids)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .BlogPosts.AsNoTracking().Where(post => ids.Contains(post.Id)).ToListAsync();
    }

    private static async Task<BlogPost> SeedPostAsync(
        AuthWebApplicationFactory factory, BlogPostStatus status, Guid batchId, DateTime? publishedAt = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var post = new BlogPost
        {
            Slug = $"post-{Guid.NewGuid():N}",
            Title = "Paying down a credit card",
            Summary = "Avalanche versus snowball, in plain terms.",
            BodyMarkdown = "Pay the highest rate first.",
            Sources = [new BlogSource { Title = "Example source", Url = "https://example.com/source" }],
            ReviewNotes = "Checked against the source.",
            BatchId = batchId,
            Status = status,
            PublishedAt = publishedAt,
        };
        db.BlogPosts.Add(post);
        await db.SaveChangesAsync();
        return post;
    }

    private static async Task<string> SeedUserAsync(AuthWebApplicationFactory factory, UserRole role)
    {
        var email = $"user.{Guid.NewGuid():N}@example.com";
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var user = new User
        {
            Email = email,
            Name = "Test User",
            Role = role,
            IsActive = true,
            EmailVerifiedAt = DateTime.UtcNow,
        };
        user.PasswordHash = hasher.HashPassword(user, Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return email;
    }

    /// <summary>Password login, then the emailed code, since the account is verified.</summary>
    private static async Task<HttpClient> SignedInAsync(AuthWebApplicationFactory factory, string email)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        if (login.StatusCode == HttpStatusCode.Accepted)
        {
            var challenge = await login.Content.ReadFromJsonAsync<LoginChallengeResponse>();
            var code = CapturingEmailSender.CodeFrom(factory.Emails.LastTo(email));
            login = await client.PostAsJsonAsync(
                "/api/auth/login/verify-code", new VerifyLoginCodeRequest(challenge!.ChallengeId, code));
        }

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }
}

/// <summary>The API with a pipeline key configured, so draft ingest is switched on.</summary>
public class BlogWebApplicationFactory : AuthWebApplicationFactory
{
    public const string IngestKey = "test-blog-ingest-key-at-least-32-chars!!";

    protected virtual string ConfiguredKey => IngestKey;

    protected override IReadOnlyDictionary<string, string?> ExtraConfig =>
        new Dictionary<string, string?> { ["BlogIngest:ApiKey"] = ConfiguredKey };
}

/// <summary>A key under the minimum length, which must stop the app at boot.</summary>
public sealed class ShortKeyBlogWebApplicationFactory : BlogWebApplicationFactory
{
    protected override string ConfiguredKey => "too-short";
}
