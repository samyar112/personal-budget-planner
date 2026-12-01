using System.Net;
using System.Net.Http.Json;
using backend.Data;
using backend.DTOs;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests;

/*
 * Test cases:
 * 1. Coverage without a session returns 401.
 * 2. No data: nothing covered, all six past months missing, not enough.
 * 3. Rows in three of the last six months are enough; the other three are named as missing.
 * 4. Rows on an excluded statement account, in the current month, or older than six months do not count.
 * 5. Another user's rows do not count.
 */
public sealed class CoverageEndpointTests : IClassFixture<AuthWebApplicationFactory>
{
    private const string Password = "Password1!";
    private const string Url = "/api/transactions/coverage";

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);
    private static readonly DateOnly ThisMonth = new(Today.Year, Today.Month, 1);

    private readonly AuthWebApplicationFactory _factory;

    public CoverageEndpointTests(AuthWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Coverage_WithoutSession_ReturnsUnauthorized()
    {
        var response = await _factory.CreateClient().GetAsync(Url);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Coverage_NoData_NothingCoveredAndNotEnough()
    {
        var (_, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);

        var coverage = await client.GetFromJsonAsync<HistoryCoverageResponse>(Url);

        Assert.Empty(coverage!.Covered);
        Assert.Equal(Months(6, 5, 4, 3, 2, 1), coverage.Missing);
        Assert.False(coverage.Enough);
    }

    [Fact]
    public async Task Coverage_ThreeOfSixMonths_IsEnoughAndNamesTheGaps()
    {
        var (userId, email) = await SeedUserAsync();
        var checking = await AddAccountAsync(userId, includeInTotals: true);
        foreach (var back in new[] { 1, 2, 4 })
        {
            await AddRowAsync(userId, checking, ThisMonth.AddMonths(-back).AddDays(3));
        }

        var client = await SignedInAsync(email);
        var coverage = await client.GetFromJsonAsync<HistoryCoverageResponse>(Url);

        Assert.Equal(Months(4, 2, 1), coverage!.Covered);
        Assert.Equal(Months(6, 5, 3), coverage.Missing);
        Assert.True(coverage.Enough);
    }

    [Fact]
    public async Task Coverage_IgnoresExcludedAccountsCurrentMonthAndOlderRows()
    {
        var (userId, email) = await SeedUserAsync();
        var checking = await AddAccountAsync(userId, includeInTotals: true);
        var statement = await AddAccountAsync(userId, includeInTotals: false);
        await AddRowAsync(userId, checking, ThisMonth.AddMonths(-1).AddDays(2));
        await AddRowAsync(userId, checking, Today);
        await AddRowAsync(userId, checking, ThisMonth.AddMonths(-7).AddDays(2));
        await AddRowAsync(userId, statement, ThisMonth.AddMonths(-2).AddDays(2));
        await AddRowAsync(userId, statement, ThisMonth.AddMonths(-3).AddDays(2));

        var client = await SignedInAsync(email);
        var coverage = await client.GetFromJsonAsync<HistoryCoverageResponse>(Url);

        Assert.Equal(Months(1), coverage!.Covered);
        Assert.False(coverage.Enough);
    }

    [Fact]
    public async Task Coverage_OtherUsersRows_DoNotCount()
    {
        var (otherId, _) = await SeedUserAsync();
        var theirs = await AddAccountAsync(otherId, includeInTotals: true);
        foreach (var back in new[] { 1, 2, 3 })
        {
            await AddRowAsync(otherId, theirs, ThisMonth.AddMonths(-back).AddDays(3));
        }

        var (_, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);
        var coverage = await client.GetFromJsonAsync<HistoryCoverageResponse>(Url);

        Assert.Empty(coverage!.Covered);
        Assert.False(coverage.Enough);
    }

    /// <summary>Calendar months the given number of months before this one, in the order given.</summary>
    private static List<CalendarMonth> Months(params int[] monthsBack) =>
        monthsBack
            .Select(back => ThisMonth.AddMonths(-back))
            .Select(month => new CalendarMonth(month.Year, month.Month))
            .ToList();

    private async Task<(Guid Id, string Email)> SeedUserAsync()
    {
        var email = $"user.{Guid.NewGuid():N}@example.com";
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var user = new User { Email = email, Name = "Test User", EmailVerifiedAt = DateTime.UtcNow };
        user.PasswordHash = hasher.HashPassword(user, Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user.Id, email);
    }

    private async Task<Guid> AddAccountAsync(Guid userId, bool includeInTotals)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = new Account
        {
            UserId = userId,
            Name = includeInTotals ? "Checking" : "Statement ending 0000",
            Source = includeInTotals ? AccountSource.Plaid : AccountSource.Statement,
            IncludeInTotals = includeInTotals,
        };
        db.Accounts.Add(account);
        await db.SaveChangesAsync();
        return account.Id;
    }

    private async Task AddRowAsync(Guid userId, Guid accountId, DateOnly date)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Transactions.Add(new Transaction
        {
            UserId = userId,
            AccountId = accountId,
            Source = TransactionSource.Seed,
            Description = "GROCERY",
            Amount = -40m,
            Date = date,
            Category = TransactionCategory.FoodAndDrink,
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
