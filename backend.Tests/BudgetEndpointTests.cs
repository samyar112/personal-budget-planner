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
 * 1. Every budget endpoint without a session returns 401.
 * 2. Every budget endpoint refuses an unverified user with 403.
 * 3. PUT creates a budget, a second PUT changes it, and there is still one row.
 * 4. PUT accepts a lower-case category and stores the upper-case code.
 * 5. PUT with a zero or negative limit returns 400 and writes nothing.
 * 6. PUT for income, transfer-in or an unknown category returns 400.
 * 7. DELETE removes the budget; a second DELETE returns 404.
 * 8. GET: spent is this calendar month only and equals spending-by-category for the same month;
 *    remaining goes negative when over.
 * 9. GET: suggestions average the last three full months, rounded to whole dollars, and leave out
 *    the current month, older months, and categories that cannot be budgeted.
 * 10. Another user's budgets and rows never appear, and their budget cannot be deleted.
 */
public sealed class BudgetEndpointTests : IClassFixture<AuthWebApplicationFactory>
{
    private const string Password = "Password1!";

    private static readonly DateOnly ThisMonth = new(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);

    private readonly AuthWebApplicationFactory _factory;

    public BudgetEndpointTests(AuthWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Budgets_WithoutSession_ReturnsUnauthorized()
    {
        var client = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/budgets")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PutAsync(client, "FOOD_AND_DRINK", 100m)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync("/api/budgets/FOOD_AND_DRINK")).StatusCode);
    }

    [Fact]
    public async Task Budgets_ForUnverifiedUser_ReturnsForbidden()
    {
        var (_, email) = await SeedUserAsync(verified: false);
        var client = await SignedInAsync(email);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/budgets")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(client, "FOOD_AND_DRINK", 100m)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync("/api/budgets/FOOD_AND_DRINK")).StatusCode);
    }

    [Fact]
    public async Task Put_CreatesThenUpdates_KeepingOneRow()
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);

        var created = await PutAsync(client, "FOOD_AND_DRINK", 400m);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var updated = await PutAsync(client, "FOOD_AND_DRINK", 350.50m);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        var body = (await updated.Content.ReadFromJsonAsync<BudgetResponse>())!;
        Assert.Equal(("FOOD_AND_DRINK", 350.50m), (body.Category, body.MonthlyLimit));
        var row = Assert.Single(await BudgetsOfAsync(userId));
        Assert.Equal(350.50m, row.MonthlyLimit);
    }

    [Fact]
    public async Task Put_LowerCaseCategory_IsStoredUpperCase()
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);

        Assert.Equal(HttpStatusCode.OK, (await PutAsync(client, "travel", 200m)).StatusCode);

        Assert.Equal("TRAVEL", Assert.Single(await BudgetsOfAsync(userId)).Category);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-25)]
    public async Task Put_NonPositiveLimit_ReturnsBadRequest(int limit)
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);

        Assert.Equal(HttpStatusCode.BadRequest, (await PutAsync(client, "FOOD_AND_DRINK", limit)).StatusCode);
        Assert.Empty(await BudgetsOfAsync(userId));
    }

    [Theory]
    [InlineData("INCOME")]
    [InlineData("TRANSFER_IN")]
    [InlineData("NOT_A_CATEGORY")]
    public async Task Put_CategoryThatCannotBeBudgeted_ReturnsBadRequest(string category)
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);

        Assert.Equal(HttpStatusCode.BadRequest, (await PutAsync(client, category, 100m)).StatusCode);
        Assert.Empty(await BudgetsOfAsync(userId));
    }

    [Fact]
    public async Task Delete_RemovesTheBudget_ThenReturnsNotFound()
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);
        await PutAsync(client, "ENTERTAINMENT", 80m);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/budgets/ENTERTAINMENT")).StatusCode);
        Assert.Empty(await BudgetsOfAsync(userId));
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync("/api/budgets/ENTERTAINMENT")).StatusCode);
    }

    [Fact]
    public async Task Get_SpentIsThisMonth_AndMatchesSpendingByCategory()
    {
        var (userId, email) = await SeedUserAsync();
        var account = await AddAccountAsync(userId);
        await AddRowAsync(userId, account, -120m, ThisMonth, "FOOD_AND_DRINK");
        await AddRowAsync(userId, account, -45.25m, ThisMonth, "FOOD_AND_DRINK");
        await AddRowAsync(userId, account, 15m, ThisMonth, "FOOD_AND_DRINK");
        await AddRowAsync(userId, account, -999m, ThisMonth.AddDays(-1), "FOOD_AND_DRINK");
        await AddRowAsync(userId, account, -300m, ThisMonth, "TRAVEL");
        var client = await SignedInAsync(email);
        await PutAsync(client, "FOOD_AND_DRINK", 200m);
        await PutAsync(client, "TRAVEL", 250m);
        await PutAsync(client, "MEDICAL", 50m);

        var result = await GetAsync<BudgetListResponse>(client, "/api/budgets");

        Assert.Equal((ThisMonth.Year, ThisMonth.Month), (result.Year, result.Month));
        Assert.Equal(
            [("TRAVEL", 250m, 300m, -50m), ("FOOD_AND_DRINK", 200m, 150.25m, 49.75m), ("MEDICAL", 50m, 0m, 50m)],
            result.Budgets.Select(budget => (budget.Category, budget.MonthlyLimit, budget.Spent, budget.Remaining)));

        var monthEnd = ThisMonth.AddMonths(1).AddDays(-1);
        var categories = await GetAsync<SpendingByCategoryResponse>(
            client, $"/api/transactions/spending/categories?from={ThisMonth:yyyy-MM-dd}&to={monthEnd:yyyy-MM-dd}");
        foreach (var budget in result.Budgets.Where(budget => budget.Spent != 0))
        {
            Assert.Equal(categories.Categories.Single(category => category.Category == budget.Category).Amount, budget.Spent);
        }
    }

    [Fact]
    public async Task Get_SuggestionsAverageTheLastThreeFullMonths()
    {
        var (userId, email) = await SeedUserAsync();
        var account = await AddAccountAsync(userId);
        await AddRowAsync(userId, account, -100m, ThisMonth.AddMonths(-1), "FOOD_AND_DRINK");
        await AddRowAsync(userId, account, -200m, ThisMonth.AddMonths(-2), "FOOD_AND_DRINK");
        await AddRowAsync(userId, account, -301m, ThisMonth.AddMonths(-3), "FOOD_AND_DRINK");
        await AddRowAsync(userId, account, -5000m, ThisMonth.AddMonths(-4), "FOOD_AND_DRINK");
        await AddRowAsync(userId, account, -5000m, ThisMonth, "FOOD_AND_DRINK");
        await AddRowAsync(userId, account, -90m, ThisMonth.AddMonths(-2), "TRAVEL");
        await AddRowAsync(userId, account, 3000m, ThisMonth.AddMonths(-1), "INCOME");
        var client = await SignedInAsync(email);

        var result = await GetAsync<BudgetListResponse>(client, "/api/budgets");

        Assert.Empty(result.Budgets);
        Assert.Equal(
            [("FOOD_AND_DRINK", 200m), ("TRAVEL", 30m)],
            result.Suggestions.Select(suggestion => (suggestion.Category, suggestion.AverageMonthlySpend)));
    }

    [Fact]
    public async Task OtherUsersBudgetsAndRows_AreNeverVisible()
    {
        var (ownerId, ownerEmail) = await SeedUserAsync();
        var ownerAccount = await AddAccountAsync(ownerId);
        await AddRowAsync(ownerId, ownerAccount, -70m, ThisMonth, "TRAVEL");
        await AddRowAsync(ownerId, ownerAccount, -70m, ThisMonth.AddMonths(-1), "TRAVEL");
        var owner = await SignedInAsync(ownerEmail);
        await PutAsync(owner, "TRAVEL", 100m);

        var (otherId, otherEmail) = await SeedUserAsync();
        var other = await SignedInAsync(otherEmail);
        await PutAsync(other, "TRAVEL", 500m);

        var seen = await GetAsync<BudgetListResponse>(other, "/api/budgets");
        var travel = Assert.Single(seen.Budgets);
        Assert.Equal((500m, 0m), (travel.MonthlyLimit, travel.Spent));
        Assert.Empty(seen.Suggestions);

        Assert.Equal(HttpStatusCode.NoContent, (await other.DeleteAsync("/api/budgets/TRAVEL")).StatusCode);
        Assert.Empty(await BudgetsOfAsync(otherId));
        Assert.Equal(100m, Assert.Single(await BudgetsOfAsync(ownerId)).MonthlyLimit);
    }

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, string category, decimal limit) =>
        client.PutAsJsonAsync($"/api/budgets/{category}", new SetBudgetRequest(limit));

    private static async Task<T> GetAsync<T>(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private async Task<List<CategoryBudget>> BudgetsOfAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.CategoryBudgets.AsNoTracking().Where(budget => budget.UserId == userId).ToListAsync();
    }

    private async Task<(Guid Id, string Email)> SeedUserAsync(bool verified = true)
    {
        var email = $"user.{Guid.NewGuid():N}@example.com";
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var user = new User { Email = email, Name = "Test User", EmailVerifiedAt = verified ? DateTime.UtcNow : null };
        user.PasswordHash = hasher.HashPassword(user, Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user.Id, email);
    }

    private async Task<Guid> AddAccountAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = new Account { UserId = userId, Name = "Checking" };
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
