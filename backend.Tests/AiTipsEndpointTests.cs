using System.Net;
using System.Net.Http.Json;
using backend.Data;
using backend.DTOs;
using backend.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests;

/*
 * Test cases:
 * 1. Without a session returns 401.
 * 2. An unverified user is refused with 403.
 * 3. Without consent returns 400; the model is not called and nothing is recorded.
 * 4. When the privacy check fails returns 422; the model is not called and nothing is recorded.
 * 5. A valid model reply returns the AI summary and 3-5 insights and records the model, prompt version and payload hash.
 * 6. A reply with a number the payload does not hold returns "unavailable" with 200; nothing is shown.
 * 7. A provider failure returns "unavailable" with 200.
 * 8. What is sent to the model is the payload alone: no description, account name or rule-chosen tip.
 * 9. Past the daily limit returns 429 and the model is not called.
 * 10. A user with no complete month gets no analysis and the model is not called, whatever other users hold.
 * 11. One invalid insight in the reply is dropped; the others and the summary stay.
 * 12. /me reports no recommendations until the first completed tips call, then reports one.
 * 13. Latest with no recommendation returns 204.
 * 14. Latest returns the newest recommendation as it was generated, marked no-store, without calling the model.
 * 15. Latest never returns another user's recommendation.
 * 16. Latest still reads a recommendation stored in the earlier format (a plain list of tips).
 */
public sealed class AiTipsEndpointTests : IClassFixture<AuthWebApplicationFactory>
{
    private const string Password = "Password1!";
    private const string Url = "/api/ai/tips";
    private const string LatestUrl = "/api/ai/tips/latest";

    /// <summary>The 5th of last month: always inside a complete month.</summary>
    private static readonly DateOnly LastMonth =
        new DateOnly(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1).AddMonths(-1).AddDays(4);

    private static readonly GenerateTipsRequest Consented = new(true);

    private readonly AuthWebApplicationFactory _factory;

    public AiTipsEndpointTests(AuthWebApplicationFactory factory)
    {
        _factory = factory;
        _factory.Advisor.Reset();
    }

    [Fact]
    public async Task Tips_WithoutSession_ReturnsUnauthorized()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync(Url, Consented);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Tips_ForUnverifiedUser_ReturnsForbidden()
    {
        var (_, email) = await SeedUserAsync(verified: false);
        var client = await SignedInAsync(email);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Url, Consented)).StatusCode);
    }

    [Fact]
    public async Task Tips_WithoutConsent_ReturnsBadRequest_AndSendsNothing()
    {
        var (userId, email) = await SeedUserWithLedgerAsync();
        var client = await SignedInAsync(email);
        var before = _factory.Advisor.Requests.Count;

        var response = await client.PostAsJsonAsync(Url, new GenerateTipsRequest(false));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, _factory.Advisor.Requests.Count);
        Assert.Equal(0, await CountRowsAsync(userId));
    }

    [Fact]
    public async Task Tips_WhenPrivacyCheckFails_ReturnsUnprocessable_AndSendsNothing()
    {
        var (userId, email) = await SeedUserWithLedgerAsync();
        var account = await AddAccountAsync(userId, "Checking");
        // A category outside our own codes reaches the payload as unknown text, which the check blocks.
        await AddRowAsync(userId, account, -50m, LastMonth, "JANE_DOE_CUSTOM", "GIFT");
        var client = await SignedInAsync(email);
        var before = _factory.Advisor.Requests.Count;

        var response = await client.PostAsJsonAsync(Url, Consented);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(before, _factory.Advisor.Requests.Count);
        Assert.Equal(0, await CountRowsAsync(userId));
    }

    [Fact]
    public async Task Tips_WithValidReply_ReturnsAiTips_AndRecordsTheGeneration()
    {
        var (userId, email) = await SeedUserWithLedgerAsync();
        var client = await SignedInAsync(email);

        var response = await client.PostAsJsonAsync(Url, Consented);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var body = (await response.Content.ReadFromJsonAsync<AiTipsResponse>())!;
        Assert.Equal("ai", body.Source);
        Assert.Equal(FakeAdvisorModel.ModelName, body.Model);
        Assert.False(string.IsNullOrWhiteSpace(body.Summary));
        Assert.InRange(body.Tips.Count, 3, 5);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.AiRecommendations.SingleAsync(recommendation => recommendation.UserId == userId);
        Assert.Equal(TipSource.Ai, row.Source);
        Assert.Equal(FakeAdvisorModel.ModelName, row.Model);
        Assert.Equal("tips.v2", row.PromptVersion);
        Assert.Matches("^[0-9a-f]{64}$", row.PayloadSha256);
    }

    [Fact]
    public async Task Me_ReportsRecommendations_OnlyAfterTheFirstTipsCall()
    {
        var (_, email) = await SeedUserWithLedgerAsync();
        var client = await SignedInAsync(email);

        Assert.False((await client.GetFromJsonAsync<MeResponse>("/api/auth/me"))!.HasAiRecommendations);

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(Url, Consented)).StatusCode);

        Assert.True((await client.GetFromJsonAsync<MeResponse>("/api/auth/me"))!.HasAiRecommendations);
    }

    [Fact]
    public async Task Tips_WithInventedNumber_ReturnsUnavailable()
    {
        var (userId, email) = await SeedUserWithLedgerAsync();
        var client = await SignedInAsync(email);
        // Every digit becomes 9, so every insight holds a number the payload does not.
        _factory.Advisor.Reply = content => System.Text.RegularExpressions.Regex.Replace(FakeAdvisorModel.Echo(content), @"\d", "9");

        var response = await client.PostAsJsonAsync(Url, Consented);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<AiTipsResponse>())!;
        Assert.Equal("unavailable", body.Source);
        Assert.Null(body.Model);
        Assert.Null(body.Summary);
        Assert.Empty(body.Tips);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.AiRecommendations.SingleAsync(recommendation => recommendation.UserId == userId);
        Assert.Equal(TipSource.Template, row.Source);
        Assert.Null(row.Model);
    }

    [Fact]
    public async Task Tips_WithOneInvalidInsight_DropsOnlyThatOne()
    {
        var (_, email) = await SeedUserWithLedgerAsync();
        var client = await SignedInAsync(email);
        _factory.Advisor.Reply = content =>
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(FakeAdvisorModel.Echo(content))!;
            node["insights"]![0]!["text"] = "You spend $9,999 a month on food.";
            return node.ToJsonString();
        };

        var response = await client.PostAsJsonAsync(Url, Consented);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<AiTipsResponse>())!;
        Assert.Equal("ai", body.Source);
        Assert.NotNull(body.Summary);
        Assert.Equal(2, body.Tips.Count);
        Assert.DoesNotContain(body.Tips, tip => tip.Text.Contains("9,999", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Tips_WhenProviderFails_ReturnsUnavailable()
    {
        var (_, email) = await SeedUserWithLedgerAsync();
        var client = await SignedInAsync(email);
        _factory.Advisor.Fail = true;

        var response = await client.PostAsJsonAsync(Url, Consented);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<AiTipsResponse>())!;
        Assert.Equal("unavailable", body.Source);
        Assert.Empty(body.Tips);
    }

    [Fact]
    public async Task Tips_RequestToModel_HoldsNoIdentifyingText()
    {
        var (_, email) = await SeedUserWithLedgerAsync();
        var client = await SignedInAsync(email);
        var before = _factory.Advisor.Requests.Count;

        await client.PostAsJsonAsync(Url, Consented);

        var sent = _factory.Advisor.Requests.Skip(before).Single();
        Assert.DoesNotContain("CORNER CAFE", sent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Jane", sent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(email, sent, StringComparison.OrdinalIgnoreCase);
        // The payload alone: no rule-chosen candidates ride along.
        Assert.DoesNotContain("candidates", sent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"metrics\"", sent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tips_PastDailyLimit_ReturnsTooManyRequests()
    {
        var (_, email) = await SeedUserWithLedgerAsync();
        var client = await SignedInAsync(email);
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(Url, Consented)).StatusCode);
        }

        var before = _factory.Advisor.Requests.Count;
        var response = await client.PostAsJsonAsync(Url, Consented);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal(before, _factory.Advisor.Requests.Count);
    }

    [Fact]
    public async Task Tips_NeverUseAnotherUsersRows()
    {
        var (_, aliceEmail) = await SeedUserAsync();
        var (bobId, _) = await SeedUserWithLedgerAsync();
        var bobAccount = await AddAccountAsync(bobId, "Bob's Checking");
        await AddRowAsync(bobId, bobAccount, -900m, LastMonth, "TRAVEL", "BOB AIRLINE");
        var alice = await SignedInAsync(aliceEmail);
        var before = _factory.Advisor.Requests.Count;

        var response = await alice.PostAsJsonAsync(Url, Consented);

        // Alice has no complete month, so there is nothing to analyse and the model is never asked.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<AiTipsResponse>())!;
        Assert.Equal("unavailable", body.Source);
        Assert.Empty(body.Tips);
        Assert.Equal(before, _factory.Advisor.Requests.Count);
    }

    [Fact]
    public async Task Latest_WithNoRecommendation_ReturnsNoContent()
    {
        var (_, email) = await SeedUserWithLedgerAsync();
        var client = await SignedInAsync(email);

        var response = await client.GetAsync(LatestUrl);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Latest_ReturnsTheNewestRecommendation_WithoutCallingTheModel()
    {
        var (_, email) = await SeedUserWithLedgerAsync();
        var client = await SignedInAsync(email);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(Url, Consented)).StatusCode);
        var second = (await (await client.PostAsJsonAsync(Url, Consented)).Content.ReadFromJsonAsync<AiTipsResponse>())!;
        var before = _factory.Advisor.Requests.Count;

        var response = await client.GetAsync(LatestUrl);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var latest = (await response.Content.ReadFromJsonAsync<AiTipsResponse>())!;
        Assert.Equal(second.CreatedAt, latest.CreatedAt);
        Assert.Equal(second.Source, latest.Source);
        Assert.Equal(second.Model, latest.Model);
        Assert.Equal(second.Summary, latest.Summary);
        Assert.Equal(second.Tips.Select(tip => (tip.Id, tip.Title, tip.Text)),
            latest.Tips.Select(tip => (tip.Id, tip.Title, tip.Text)));
        Assert.Equal(second.DataGaps, latest.DataGaps);
        Assert.Equal(before, _factory.Advisor.Requests.Count);
    }

    [Fact]
    public async Task Latest_NeverReturnsAnotherUsersRecommendation()
    {
        var (_, aliceEmail) = await SeedUserWithLedgerAsync();
        var (_, bobEmail) = await SeedUserWithLedgerAsync();
        var bob = await SignedInAsync(bobEmail);
        Assert.Equal(HttpStatusCode.OK, (await bob.PostAsJsonAsync(Url, Consented)).StatusCode);
        var alice = await SignedInAsync(aliceEmail);

        var response = await alice.GetAsync(LatestUrl);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Latest_ReadsARecommendationStoredInTheEarlierFormat()
    {
        var (userId, email) = await SeedUserWithLedgerAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AiRecommendations.Add(new AiRecommendation
            {
                UserId = userId,
                PayloadSha256 = new string('a', 64),
                PromptVersion = "tips.v1",
                Source = TipSource.Mixed,
                Model = "old/model",
                TipsJson = "[{\"id\":\"EMERGENCY_BUFFER\",\"title\":\"Build a cash buffer\",\"text\":\"Put $100 aside.\",\"source\":\"template\",\"steps\":[]}]",
            });
            await db.SaveChangesAsync();
        }

        var latest = (await (await (await SignedInAsync(email)).GetAsync(LatestUrl)).Content.ReadFromJsonAsync<AiTipsResponse>())!;

        Assert.Equal("mixed", latest.Source);
        Assert.Null(latest.Summary);
        Assert.Equal("Build a cash buffer", Assert.Single(latest.Tips).Title);
    }

    /// <summary>Income, rent and food last month: one complete month, enough for an analysis.</summary>
    private async Task<(Guid Id, string Email)> SeedUserWithLedgerAsync()
    {
        var (userId, email) = await SeedUserAsync();
        var account = await AddAccountAsync(userId, "Jane's Checking");
        await AddRowAsync(userId, account, 3000m, LastMonth, "INCOME", "PAYROLL ACME CORP");
        await AddRowAsync(userId, account, -1200m, LastMonth, "RENT_AND_UTILITIES", "LANDLORD LLC");
        await AddRowAsync(userId, account, -412.35m, LastMonth, "FOOD_AND_DRINK", "CORNER CAFE 5550123");
        return (userId, email);
    }

    private async Task<int> CountRowsAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.AiRecommendations.CountAsync(row => row.UserId == userId);
    }

    private async Task<(Guid Id, string Email)> SeedUserAsync(bool verified = true)
    {
        var email = $"user.{Guid.NewGuid():N}@example.com";
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var user = new User { Email = email, Name = "Jane Tester", EmailVerifiedAt = verified ? DateTime.UtcNow : null };
        user.PasswordHash = hasher.HashPassword(user, Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user.Id, email);
    }

    private async Task<Guid> AddAccountAsync(Guid userId, string name)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = new Account { UserId = userId, Name = name };
        db.Accounts.Add(account);
        await db.SaveChangesAsync();
        return account.Id;
    }

    private async Task AddRowAsync(Guid userId, Guid accountId, decimal amount, DateOnly date, string category, string description)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Transactions.Add(new Transaction
        {
            UserId = userId,
            AccountId = accountId,
            Source = TransactionSource.Seed,
            Description = description,
            Amount = amount,
            Date = date,
            Category = category,
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Password login, plus the emailed code when the account is verified.</summary>
    private async Task<HttpClient> SignedInAsync(string email)
    {
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        if (login.StatusCode == HttpStatusCode.Accepted)
        {
            var challenge = await login.Content.ReadFromJsonAsync<LoginChallengeResponse>();
            var code = CapturingEmailSender.CodeFrom(_factory.Emails.LastTo(email));
            login = await client.PostAsJsonAsync(
                "/api/auth/login/verify-code", new VerifyLoginCodeRequest(challenge!.ChallengeId, code));
        }

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }
}

