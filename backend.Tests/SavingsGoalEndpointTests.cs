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
 * 1. Every goal endpoint without a session returns 401.
 * 2. Every goal endpoint refuses an unverified user with 403, and an expired trial with 402.
 * 3. POST creates a goal (name trimmed), PUT changes it, DELETE removes it; a second DELETE returns 404.
 * 4. Invalid name, amounts or target date return 400 and write nothing.
 * 5. An overdue goal can still be updated without moving its date.
 * 6. The surplus is average income minus spending over complete months, leaving out the current month and
 *    accounts not counted in totals, and equals the AI payload's net cash flow mean.
 * 7. With a surplus: progress, monthly amount and estimated finish, with and without a target date.
 * 8. A target date that needs more than the surplus is "behind"; a passed date is "overdue"; a full goal is "reached".
 * 9. No complete month, or no surplus, gives that status and no finish date.
 * 10. A tiny surplus against a huge target gives no finish date rather than an error.
 * 11. Another user's goals never appear and cannot be changed or deleted.
 * 12. No more than 50 goals per user.
 * 13. A goal name never appears in the AI payload.
 * 14. A date less than a month away is on track when the surplus covers what is left, behind when it does not.
 */
public sealed class SavingsGoalEndpointTests : IClassFixture<AuthWebApplicationFactory>
{
    private const string Password = "Password1!";

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);
    private static readonly DateOnly ThisMonth = new(Today.Year, Today.Month, 1);

    private readonly AuthWebApplicationFactory _factory;

    public SavingsGoalEndpointTests(AuthWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Goals_WithoutSession_ReturnsUnauthorized()
    {
        var client = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/goals")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(client, Goal())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PutAsync(client, Guid.NewGuid(), Goal())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync($"/api/goals/{Guid.NewGuid()}")).StatusCode);
    }

    [Theory]
    [InlineData(false, false, HttpStatusCode.Forbidden)]
    [InlineData(true, true, HttpStatusCode.PaymentRequired)]
    public async Task Goals_WithoutAccess_AreRefused(bool verified, bool trialExpired, HttpStatusCode expected)
    {
        var (_, email) = await SeedUserAsync(verified, trialExpired);
        var client = await SignedInAsync(email);

        Assert.Equal(expected, (await client.GetAsync("/api/goals")).StatusCode);
        Assert.Equal(expected, (await PostAsync(client, Goal())).StatusCode);
        Assert.Equal(expected, (await PutAsync(client, Guid.NewGuid(), Goal())).StatusCode);
        Assert.Equal(expected, (await client.DeleteAsync($"/api/goals/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task CreateUpdateDelete_RoundTrips()
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);

        var created = await PostAsync(client, Goal("  New car  ", 2000m, 250m, Today.AddMonths(6)));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<GoalResponse>())!.Id;
        var row = Assert.Single(await GoalsOfAsync(userId));
        Assert.Equal(("New car", 2000m, 250m), (row.Name, row.TargetAmount, row.SavedAmount));

        Assert.Equal(HttpStatusCode.OK, (await PutAsync(client, id, Goal("Used car", 1500m, 300m))).StatusCode);
        row = Assert.Single(await GoalsOfAsync(userId));
        Assert.Equal(("Used car", 1500m, 300m, (DateOnly?)null), (row.Name, row.TargetAmount, row.SavedAmount, row.TargetDate));

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/goals/{id}")).StatusCode);
        Assert.Empty(await GoalsOfAsync(userId));
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/goals/{id}")).StatusCode);
    }

    [Theory]
    [InlineData("   ", 100, 0, 30)]
    [InlineData("x", 0, 0, 30)]
    [InlineData("x", -5, 0, 30)]
    [InlineData("x", 2_000_000_000, 0, 30)]
    [InlineData("x", 100, -1, 30)]
    [InlineData("x", 100, 2_000_000_000, 30)]
    [InlineData("x", 100, 0, -1)]
    [InlineData("x", 100, 0, 40_000)]
    public async Task InvalidGoal_ReturnsBadRequest(string name, int target, int saved, int daysAhead)
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);

        var response = await PostAsync(client, Goal(name, target, saved, Today.AddDays(daysAhead)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await GoalsOfAsync(userId));
    }

    [Fact]
    public async Task NameOverTheLimit_ReturnsBadRequest()
    {
        var (_, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(client, Goal(new string('a', 101)))).StatusCode);
    }

    [Fact]
    public async Task OverdueGoal_CanBeUpdated_ButNotMovedToAnotherPastDate()
    {
        var (userId, email) = await SeedUserAsync();
        var id = await AddGoalAsync(userId, 1000m, 100m, Today.AddDays(-10));
        var client = await SignedInAsync(email);

        Assert.Equal(HttpStatusCode.OK,
            (await PutAsync(client, id, Goal("x", 1000m, 200m, Today.AddDays(-10)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await PutAsync(client, id, Goal("x", 1000m, 200m, Today.AddDays(-9)))).StatusCode);
    }

    [Fact]
    public async Task Surplus_AveragesCompleteMonthsOnCountedAccounts_AndMatchesTheAiPayload()
    {
        var (userId, email) = await SeedUserAsync();
        var account = await AddAccountAsync(userId);
        var excluded = await AddAccountAsync(userId, includeInTotals: false);
        await AddRowAsync(userId, account, 3000m, ThisMonth.AddMonths(-2), "INCOME");
        await AddRowAsync(userId, account, -2000m, ThisMonth.AddMonths(-2), "FOOD_AND_DRINK");
        await AddRowAsync(userId, account, 3000m, ThisMonth.AddMonths(-1), "INCOME");
        await AddRowAsync(userId, account, -2500m, ThisMonth.AddMonths(-1), "RENT_AND_UTILITIES");
        await AddRowAsync(userId, account, -500m, ThisMonth.AddMonths(-1), "TRANSFER_OUT");
        await AddRowAsync(userId, account, -9000m, ThisMonth, "TRAVEL");
        await AddRowAsync(userId, account, -9000m, ThisMonth.AddMonths(-7), "TRAVEL");
        await AddRowAsync(userId, excluded, -9000m, ThisMonth.AddMonths(-1), "TRAVEL");
        var client = await SignedInAsync(email);

        var result = await ListAsync(client);
        var preview = (await client.GetFromJsonAsync<AiPayloadPreviewResponse>("/api/ai/payload-preview"))!;

        Assert.Equal((750m, 2), (result.MonthlySurplus, result.MonthsAveraged));
        Assert.Equal(preview.Payload.Metrics.Single(metric => metric.Id == "net_cash_flow_mean").Value, result.MonthlySurplus);
    }

    [Fact]
    public async Task Plan_UsesTheSurplus()
    {
        var (userId, email) = await SeedWithSurplusAsync(500m);
        await AddGoalAsync(userId, 2000m, 500m, null);
        await AddGoalAsync(userId, 2000m, 500m, Today.AddMonths(5));
        var client = await SignedInAsync(email);

        var goals = (await ListAsync(client)).Goals;

        Assert.Equal((25, 500m, Today.AddMonths(3), "on_track"), Plan(goals[0]));
        Assert.Equal((25, 300m, Today.AddMonths(3), "on_track"), Plan(goals[1]));
    }

    [Fact]
    public async Task Plan_FlagsBehindOverdueAndReached()
    {
        var (userId, email) = await SeedWithSurplusAsync(500m);
        await AddGoalAsync(userId, 2000m, 0m, Today.AddMonths(2));
        await AddGoalAsync(userId, 2000m, 1999m, Today.AddDays(-1));
        await AddGoalAsync(userId, 2000m, 2500m, Today.AddDays(-1));
        var client = await SignedInAsync(email);

        var goals = (await ListAsync(client)).Goals;

        Assert.Equal((0, 1000m, Today.AddMonths(4), "behind"), Plan(goals[0]));
        Assert.Equal((99, (decimal?)null, Today.AddMonths(1), "overdue"), Plan(goals[1]));
        Assert.Equal((100, (decimal?)null, (DateOnly?)null, "reached"), Plan(goals[2]));
    }

    [Theory]
    [InlineData(0, 100, "on_track")]
    [InlineData(20, 100, "on_track")]
    [InlineData(20, 500, "on_track")]
    [InlineData(20, 501, "behind")]
    public async Task Plan_DueWithinAMonth_ComparesWhatIsLeftWithTheSurplus(int daysAhead, int target, string status)
    {
        var (userId, email) = await SeedWithSurplusAsync(500m);
        await AddGoalAsync(userId, target, 0m, Today.AddDays(daysAhead));
        var client = await SignedInAsync(email);

        var goal = Assert.Single((await ListAsync(client)).Goals);

        Assert.Equal((target, status), (goal.MonthlyAmount, goal.Status));
    }

    [Theory]
    [InlineData(null, "no_history")]
    [InlineData(0, "no_surplus")]
    [InlineData(-200, "no_surplus")]
    public async Task Plan_WithoutASurplus_HasNoFinishDate(int? surplus, string status)
    {
        var (userId, email) = surplus is { } value ? await SeedWithSurplusAsync(value) : await SeedUserAsync();
        await AddGoalAsync(userId, 1200m, 0m, null);
        await AddGoalAsync(userId, 1200m, 0m, Today.AddMonths(4));
        var client = await SignedInAsync(email);

        var result = await ListAsync(client);

        Assert.Equal((decimal?)surplus, result.MonthlySurplus);
        Assert.Equal((0, (decimal?)null, (DateOnly?)null, status), Plan(result.Goals[0]));
        Assert.Equal((0, 300m, (DateOnly?)null, status), Plan(result.Goals[1]));
    }

    [Fact]
    public async Task Plan_TinySurplusAgainstHugeTarget_HasNoFinishDate()
    {
        var (userId, email) = await SeedWithSurplusAsync(0.01m);
        await AddGoalAsync(userId, 1_000_000_000m, 0m, null);
        var client = await SignedInAsync(email);

        Assert.Null(Assert.Single((await ListAsync(client)).Goals).EstimatedFinish);
    }

    [Fact]
    public async Task OtherUsersGoals_AreNeverVisible()
    {
        var (ownerId, _) = await SeedUserAsync();
        var id = await AddGoalAsync(ownerId, 1000m, 100m, null);
        var (_, otherEmail) = await SeedUserAsync();
        var other = await SignedInAsync(otherEmail);

        Assert.Empty((await ListAsync(other)).Goals);
        Assert.Equal(HttpStatusCode.NotFound, (await PutAsync(other, id, Goal("mine now"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"/api/goals/{id}")).StatusCode);
        Assert.Equal("Car", Assert.Single(await GoalsOfAsync(ownerId)).Name);
    }

    [Fact]
    public async Task Create_BeyondTheLimit_ReturnsBadRequest()
    {
        var (userId, email) = await SeedUserAsync();
        for (var i = 0; i < 50; i++)
        {
            await AddGoalAsync(userId, 100m, 0m, null);
        }

        var client = await SignedInAsync(email);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(client, Goal())).StatusCode);
        Assert.Equal(50, (await GoalsOfAsync(userId)).Count);
    }

    [Fact]
    public async Task GoalName_IsNeverInTheAiPayload()
    {
        var (userId, email) = await SeedWithSurplusAsync(500m);
        var client = await SignedInAsync(email);
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(client, Goal("Zanzibar honeymoon"))).StatusCode);

        var preview = await client.GetAsync("/api/ai/payload-preview");

        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        Assert.DoesNotContain("Zanzibar", await preview.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    private static (int, decimal?, DateOnly?, string) Plan(GoalResponse goal) =>
        (goal.ProgressPercent, goal.MonthlyAmount, goal.EstimatedFinish, goal.Status);

    private static SaveGoalRequest Goal(
        string name = "Car", decimal target = 2000m, decimal saved = 0m, DateOnly? date = null) =>
        new(name, target, saved, date);

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, SaveGoalRequest goal) =>
        client.PostAsJsonAsync("/api/goals", goal);

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, Guid id, SaveGoalRequest goal) =>
        client.PutAsJsonAsync($"/api/goals/{id}", goal);

    private static async Task<GoalListResponse> ListAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/goals");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<GoalListResponse>())!;
    }

    private async Task<List<SavingsGoal>> GoalsOfAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.SavingsGoals.AsNoTracking().Where(goal => goal.UserId == userId).ToListAsync();
    }

    /// <summary>Goals list oldest first, so each added one is stamped after the last.</summary>
    private async Task<Guid> AddGoalAsync(Guid userId, decimal target, decimal saved, DateOnly? date)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var count = await db.SavingsGoals.CountAsync(goal => goal.UserId == userId);
        var goal = new SavingsGoal
        {
            UserId = userId,
            Name = "Car",
            TargetAmount = target,
            SavedAmount = saved,
            TargetDate = date,
            CreatedAt = DateTime.UtcNow.AddMinutes(count),
        };
        db.SavingsGoals.Add(goal);
        await db.SaveChangesAsync();
        return goal.Id;
    }

    /// <summary>One complete month of history whose income minus spending is <paramref name="surplus"/>.</summary>
    private async Task<(Guid Id, string Email)> SeedWithSurplusAsync(decimal surplus)
    {
        var (userId, email) = await SeedUserAsync();
        var account = await AddAccountAsync(userId);
        await AddRowAsync(userId, account, 1000m + surplus, ThisMonth.AddMonths(-1), "INCOME");
        await AddRowAsync(userId, account, -1000m, ThisMonth.AddMonths(-1), "FOOD_AND_DRINK");
        return (userId, email);
    }

    private async Task<(Guid Id, string Email)> SeedUserAsync(bool verified = true, bool trialExpired = false)
    {
        var email = $"user.{Guid.NewGuid():N}@example.com";
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var user = new User { Email = email, Name = "Test User", EmailVerifiedAt = verified ? DateTime.UtcNow : null };
        if (trialExpired)
        {
            user.DateEntered = DateTime.UtcNow.AddDays(-60);
        }

        user.PasswordHash = hasher.HashPassword(user, Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user.Id, email);
    }

    private async Task<Guid> AddAccountAsync(Guid userId, bool includeInTotals = true)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = new Account { UserId = userId, Name = "Checking", IncludeInTotals = includeInTotals };
        db.Accounts.Add(account);
        await db.SaveChangesAsync();
        return account.Id;
    }

    private async Task AddRowAsync(Guid userId, Guid accountId, decimal amount, DateOnly date, string category)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Transactions.Add(new Transaction
        {
            UserId = userId,
            AccountId = accountId,
            Source = TransactionSource.Seed,
            Description = "row",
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
