using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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
 * 1. Changing a category without a session returns 401, and 403 for an unverified user.
 * 2. A category outside the ledger's set returns 400 and changes nothing.
 * 3. Another user's row is 404, the same as one that does not exist, and is not changed.
 * 4. Without applyToSimilar only the chosen row changes; the list says how many rows are similar.
 * 5. With applyToSimilar, rows with the same description apart from dates and numbers change too, but not
 *    money the other way, a different payee, or another user's rows.
 * 6. Choosing "Cash & payments to people" still counts as spending in the summary.
 * 7. The match key ignores case, spacing, dates and numbers, and keeps money in and money out apart.
 * 8. A subcategory is kept only when it belongs to the chosen category.
 */
public sealed class CategoryRuleTests : IClassFixture<AuthWebApplicationFactory>
{
    private const string Password = "Password1!";

    private readonly AuthWebApplicationFactory _factory;

    public CategoryRuleTests(AuthWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Change_WithoutSession_OrUnverified_IsRefused()
    {
        var (userId, email) = await SeedUserAsync(verified: false);
        var ids = await AddRowsAsync(userId, ("CORNER DELI", -8m));

        var anonymous = await PutAsync(_factory.CreateClient(), ids[0], TransactionCategory.Travel);
        var unverified = await PutAsync(await SignedInAsync(email), ids[0], TransactionCategory.Travel);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, unverified.StatusCode);
    }

    [Fact]
    public async Task Change_UnknownCategory_IsRejected()
    {
        var (userId, email) = await SeedUserAsync();
        var ids = await AddRowsAsync(userId, ("CORNER DELI", -8m));

        var response = await PutAsync(await SignedInAsync(email), ids[0], "SNACKS");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(TransactionCategory.Other, (await RowAsync(ids[0])).Category);
    }

    [Fact]
    public async Task Change_AnotherUsersRow_IsNotFound()
    {
        var (_, email) = await SeedUserAsync();
        var (otherId, _) = await SeedUserAsync();
        var ids = await AddRowsAsync(otherId, ("CORNER DELI", -8m));
        var client = await SignedInAsync(email);

        var response = await PutAsync(client, ids[0], TransactionCategory.Travel, applyToSimilar: true);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(TransactionCategory.Other, (await RowAsync(ids[0])).Category);
    }

    [Fact]
    public async Task Change_OneRowOnly_LeavesSimilarRows_AndListCountsThem()
    {
        var (userId, email) = await SeedUserAsync();
        var ids = await AddRowsAsync(userId, ("CORNER DELI #12", -8m), ("CORNER DELI #99", -9m), ("BOOK STORE", -20m));
        var client = await SignedInAsync(email);

        var list = await client.GetFromJsonAsync<JsonElement>("/api/transactions");
        var similar = list.GetProperty("items").EnumerateArray()
            .ToDictionary(item => item.GetProperty("id").GetGuid(), item => item.GetProperty("similarCount").GetInt32());
        var response = await PutAsync(client, ids[0], TransactionCategory.FoodAndDrink);

        Assert.Equal((1, 1, 0), (similar[ids[0]], similar[ids[1]], similar[ids[2]]));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(TransactionCategory.FoodAndDrink, (await RowAsync(ids[0])).Category);
        Assert.Equal(TransactionCategory.Other, (await RowAsync(ids[1])).Category);
    }

    [Fact]
    public async Task Change_ApplyToSimilar_ChangesOnlyTheSamePayeeInTheSameDirection()
    {
        var (userId, email) = await SeedUserAsync();
        var (otherId, _) = await SeedUserAsync();
        var ids = await AddRowsAsync(
            userId,
            ("CORNER DELI 10/03 #4411", -8m),
            ("corner   deli 11/17 #9020", -12m),
            ("CORNER DELI OCT 5 REF AB12CD", -3m),
            ("CORNER DELI #4411", 8m),
            ("CORNER BAKERY", -5m));
        var theirs = await AddRowsAsync(otherId, ("CORNER DELI", -8m));
        var client = await SignedInAsync(email);

        var response = await PutAsync(client, ids[0], TransactionCategory.FoodAndDrink, applyToSimilar: true);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // "REF" is a word, so the third row is a different payee text.
        Assert.Equal(2, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("updated").GetInt32());
        Assert.Equal(TransactionCategory.FoodAndDrink, (await RowAsync(ids[1])).Category);
        foreach (var untouched in new[] { ids[2], ids[3], ids[4], theirs[0] })
        {
            Assert.Equal(TransactionCategory.Other, (await RowAsync(untouched)).Category);
        }
    }

    [Fact]
    public async Task Change_ToPaymentsToPeople_CountsAsSpending()
    {
        var (userId, email) = await SeedUserAsync();
        var ids = await AddRowsAsync(userId, ("LANDLORD", -700m));
        var client = await SignedInAsync(email);

        await PutAsync(client, ids[0], TransactionCategory.TransferOut);
        var summary = await client.GetFromJsonAsync<TransactionSummaryResponse>("/api/transactions/summary");

        Assert.Equal(TransactionCategory.OtherTransferOut, (await RowAsync(ids[0])).Subcategory);
        Assert.Equal(700m, summary!.Expenses);
    }

    [Theory]
    [InlineData("SQ *CORNER DELI #0042 10/03", -1, "OUT SQ CORNER DELI")]
    [InlineData("  sq corner   deli 03 Oct", -1, "OUT SQ CORNER DELI")]
    [InlineData("SQ CORNER DELI", 1, "IN SQ CORNER DELI")]
    [InlineData("MAY FLOWERS MARKET 12", -1, "OUT MAY FLOWERS MARKET")]
    [InlineData("10/03 4411 #92", -1, null)]
    public void MatchKey_IgnoresDatesAndNumbers(string description, int amount, string? expected) =>
        Assert.Equal(expected, CategoryRules.MatchKey(description, amount));

    [Theory]
    [InlineData(TransactionCategory.LoanPayments, TransactionCategory.CreditCardPayment, TransactionCategory.CreditCardPayment)]
    [InlineData(TransactionCategory.Travel, "FOOD_AND_DRINK_COFFEE", null)]
    [InlineData(TransactionCategory.TransferOut, "TRANSFER_OUT_ACCOUNT_TRANSFER", TransactionCategory.OtherTransferOut)]
    [InlineData(TransactionCategory.TransferOut, TransactionCategory.CashWithdrawal, TransactionCategory.CashWithdrawal)]
    public void Choose_KeepsOnlyAFittingSubcategory(string category, string current, string? expected) =>
        Assert.Equal(expected, CategoryRules.Choose(category, current).Subcategory);

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, Guid id, string category, bool applyToSimilar = false) =>
        client.PutAsJsonAsync($"/api/transactions/{id}/category", new { category, applyToSimilar });

    private async Task<Transaction> RowAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Transactions.AsNoTracking().SingleAsync(row => row.Id == id);
    }

    private async Task<List<Guid>> AddRowsAsync(Guid userId, params (string Description, decimal Amount)[] rows)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = new Account { UserId = userId, Name = "Checking" };
        db.Accounts.Add(account);
        var added = rows.Select(row => new Transaction
        {
            UserId = userId,
            AccountId = account.Id,
            Source = TransactionSource.Seed,
            Description = row.Description,
            Amount = row.Amount,
            Date = new DateOnly(2026, 10, 1),
            Category = TransactionCategory.Other,
        }).ToList();
        db.Transactions.AddRange(added);
        await db.SaveChangesAsync();
        return added.Select(row => row.Id).ToList();
    }

    private async Task<(Guid Id, string Email)> SeedUserAsync(bool verified = true)
    {
        var email = $"user.{Guid.NewGuid():N}@example.com";
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var user = new User
        {
            Email = email,
            Name = "Test User",
            EmailVerifiedAt = verified ? DateTime.UtcNow : null,
        };
        user.PasswordHash = hasher.HashPassword(user, Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user.Id, email);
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
