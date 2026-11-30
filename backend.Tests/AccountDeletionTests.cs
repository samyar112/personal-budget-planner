using System.Net;
using System.Net.Http.Json;
using backend.Controllers;
using backend.Data;
using backend.DTOs;
using backend.Extensions;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests;

/*
 * Test cases:
 * 1. Requesting a deletion code needs a session (401) and is refused for admins (403); a user gets a code by email.
 * 2. A wrong code changes nothing: no Stripe or Plaid call, no pending deletion.
 * 3. Codes are bound to their purpose: a login code cannot confirm a deletion, and a deletion code cannot log in.
 * 4. Confirming deletes the Stripe customer and removes every bank at Plaid, marks the account pending,
 *    clears the cookies and emails the purge date.
 * 5. After confirming, the old access token and refresh token are refused.
 * 6. A Stripe failure answers 502 with a message; nothing is marked and Plaid is not called.
 * 7. A Plaid failure answers 502 with a message; nothing is marked.
 * 8. While pending, a fresh sign-in sees /me with the purge date and nothing else (403); restore reopens the app.
 * 9. An expired trial can still request and confirm a deletion.
 * 10. The purge removes only accounts past the grace period, with all their rows; other users are untouched
 *     and admin audit entries survive with the target cleared.
 * 11. The code endpoints are rate-limited with the same policies as the login code.
 * 12. A code is sent only when the retyped email matches the account (case and spaces ignored); otherwise 400.
 */
public sealed class AccountDeletionTests : IClassFixture<AuthWebApplicationFactory>
{
    private const string Password = "Password1!";

    private readonly AuthWebApplicationFactory _factory;

    public AccountDeletionTests(AuthWebApplicationFactory factory)
    {
        _factory = factory;
        _factory.Billing.Fail = false;
    }

    [Fact]
    public async Task RequestCode_NeedsSession_RefusesAdmins_AndEmailsUsers()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().PostAsJsonAsync(
            "/api/account/deletion/code", new RequestDeletionCodeRequest("anyone@example.com"))).StatusCode);

        var (_, adminEmail) = await SeedUserAsync(role: UserRole.Admin);
        var admin = await SignedInAsync(adminEmail);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync(
            "/api/account/deletion/code", new RequestDeletionCodeRequest(adminEmail))).StatusCode);

        var (_, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);
        var sentBefore = _factory.Emails.Sent.Count(message => message.To == email);

        var response = await client.PostAsJsonAsync(
            "/api/account/deletion/code", new RequestDeletionCodeRequest($"  {email.ToUpperInvariant()} "));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.NotNull(await response.Content.ReadFromJsonAsync<DeletionCodeResponse>());
        Assert.Equal(sentBefore + 1, _factory.Emails.Sent.Count(message => message.To == email));
        Assert.Matches(@"\b\d{6}\b", _factory.Emails.LastTo(email).TextBody);
    }

    [Fact]
    public async Task RequestCode_WithMismatchedEmail_Returns400_AndSendsNothing()
    {
        var (_, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);
        var sentBefore = _factory.Emails.Sent.Count(message => message.To == email);

        var wrong = await client.PostAsJsonAsync(
            "/api/account/deletion/code", new RequestDeletionCodeRequest($"other.{email}"));
        var missing = await client.PostAsJsonAsync("/api/account/deletion/code", new { });

        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(sentBefore, _factory.Emails.Sent.Count(message => message.To == email));
    }

    [Fact]
    public async Task Confirm_WithWrongCode_ChangesNothing()
    {
        var customerId = NewCustomerId();
        var (userId, email) = await SeedUserAsync(customerId: customerId);
        var accessToken = await SeedPlaidItemAsync(userId);
        var client = await SignedInAsync(email);
        var challenge = await RequestCodeAsync(client, email);
        var realCode = CapturingEmailSender.CodeFrom(_factory.Emails.LastTo(email));
        var wrongCode = realCode == "000000" ? "111111" : "000000";

        var response = await client.PostAsJsonAsync(
            "/api/account/deletion", new ConfirmDeletionRequest(challenge.ChallengeId, wrongCode));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain(customerId, _factory.Billing.CustomersDeleted);
        Assert.DoesNotContain(accessToken, _factory.Plaid.RemovedAccessTokens);
        var user = await FindAsync(userId);
        Assert.Null(user!.DeletionRequestedAt);
        Assert.Equal(customerId, user.StripeCustomerId);
    }

    [Fact]
    public async Task Codes_AreBoundToTheirPurpose()
    {
        var (userId, email) = await SeedUserAsync();
        var signedIn = await SignedInAsync(email);

        // A login code, still unused, cannot confirm a deletion.
        var login = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        var loginChallenge = (await login.Content.ReadFromJsonAsync<LoginChallengeResponse>())!;
        var loginCode = CapturingEmailSender.CodeFrom(_factory.Emails.LastTo(email));
        var misuse = await signedIn.PostAsJsonAsync(
            "/api/account/deletion", new ConfirmDeletionRequest(loginChallenge.ChallengeId, loginCode));
        Assert.Equal(HttpStatusCode.BadRequest, misuse.StatusCode);
        Assert.Null((await FindAsync(userId))!.DeletionRequestedAt);

        // A deletion code cannot finish a login.
        var deletion = await RequestCodeAsync(signedIn, email);
        var deletionCode = CapturingEmailSender.CodeFrom(_factory.Emails.LastTo(email));
        var stranger = _factory.CreateClient();
        var loginAttempt = await stranger.PostAsJsonAsync(
            "/api/auth/login/verify-code", new VerifyLoginCodeRequest(deletion.ChallengeId, deletionCode));
        Assert.Equal(HttpStatusCode.Unauthorized, loginAttempt.StatusCode);
    }

    [Fact]
    public async Task Confirm_DisconnectsStripeAndPlaid_MarksPending_AndClearsCookies()
    {
        var customerId = NewCustomerId();
        var (userId, email) = await SeedUserAsync(customerId: customerId, subscriptionStatus: "active");
        var firstToken = await SeedPlaidItemAsync(userId);
        var secondToken = await SeedPlaidItemAsync(userId);
        var client = await SignedInAsync(email);

        var response = await ConfirmAsync(client, email);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<DeletionScheduledResponse>();
        Assert.InRange(body!.PurgeAt, DateTime.UtcNow.AddDays(29), DateTime.UtcNow.AddDays(31));
        Assert.Contains(customerId, _factory.Billing.CustomersDeleted);
        Assert.Contains(firstToken, _factory.Plaid.RemovedAccessTokens);
        Assert.Contains(secondToken, _factory.Plaid.RemovedAccessTokens);

        var user = await FindAsync(userId);
        Assert.NotNull(user!.DeletionRequestedAt);
        Assert.Null(user.StripeCustomerId);
        Assert.Equal("canceled", user.SubscriptionStatus);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await db.PlaidItems.AnyAsync(item => item.UserId == userId));
        }

        var cleared = response.Headers.GetValues("Set-Cookie").ToList();
        Assert.Contains(cleared, cookie => cookie.StartsWith($"{AuthCookie.AccessTokenName}=;"));
        Assert.Contains(cleared, cookie => cookie.StartsWith($"{AuthCookie.RefreshTokenName}=;"));
        Assert.Contains("restore", _factory.Emails.LastTo(email).TextBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Confirm_OldAccessAndRefreshTokens_AreRefused()
    {
        var (_, email) = await SeedUserAsync();
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        var challenge = await login.Content.ReadFromJsonAsync<LoginChallengeResponse>();
        var verified = await client.PostAsJsonAsync("/api/auth/login/verify-code", new VerifyLoginCodeRequest(
            challenge!.ChallengeId, CapturingEmailSender.CodeFrom(_factory.Emails.LastTo(email))));
        var setCookies = verified.Headers.GetValues("Set-Cookie").ToList();
        var cookies = string.Join("; ",
            CookieFrom(setCookies, AuthCookie.AccessTokenName), CookieFrom(setCookies, AuthCookie.RefreshTokenName));

        Assert.Equal(HttpStatusCode.OK, (await ConfirmAsync(client, email)).StatusCode);

        // The cookies as they were before deletion, replayed by a client with no cookie jar.
        var replay = _factory.CreateDefaultClient();
        using var meRequest = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        meRequest.Headers.Add("Cookie", cookies);
        Assert.Equal(HttpStatusCode.Unauthorized, (await replay.SendAsync(meRequest)).StatusCode);

        using var refreshRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        refreshRequest.Headers.Add("Cookie", cookies);
        Assert.Equal(HttpStatusCode.Unauthorized, (await replay.SendAsync(refreshRequest)).StatusCode);
    }

    [Fact]
    public async Task Confirm_WhenStripeFails_Returns502_AndMarksNothing()
    {
        var customerId = NewCustomerId();
        var (userId, email) = await SeedUserAsync(customerId: customerId);
        var accessToken = await SeedPlaidItemAsync(userId);
        var client = await SignedInAsync(email);
        var challenge = await RequestCodeAsync(client, email);
        var code = CapturingEmailSender.CodeFrom(_factory.Emails.LastTo(email));
        _factory.Billing.Fail = true;

        var response = await client.PostAsJsonAsync("/api/account/deletion", new ConfirmDeletionRequest(challenge.ChallengeId, code));

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace(
            (await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>())?.Detail));
        Assert.DoesNotContain(accessToken, _factory.Plaid.RemovedAccessTokens);
        var user = await FindAsync(userId);
        Assert.Null(user!.DeletionRequestedAt);
        Assert.Equal(customerId, user.StripeCustomerId);
    }

    [Fact]
    public async Task Confirm_WhenPlaidFails_Returns502_AndMarksNothing()
    {
        var (userId, email) = await SeedUserAsync();
        var accessToken = await SeedPlaidItemAsync(userId);
        _factory.Plaid.FailRemove(accessToken, "INTERNAL_SERVER_ERROR", HttpStatusCode.InternalServerError);
        var client = await SignedInAsync(email);

        var response = await ConfirmAsync(client, email);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace(
            (await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>())?.Detail));
        Assert.Null((await FindAsync(userId))!.DeletionRequestedAt);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/transactions")).StatusCode);
    }

    [Fact]
    public async Task Pending_FreshSignIn_SeesOnlyRestore_AndRestoreReopens()
    {
        var (userId, email) = await SeedUserAsync();
        Assert.Equal(HttpStatusCode.OK, (await ConfirmAsync(await SignedInAsync(email), email)).StatusCode);

        var client = await SignedInAsync(email);
        var me = await client.GetFromJsonAsync<MeResponse>("/api/auth/me");
        Assert.NotNull(me!.DeletionScheduledFor);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/transactions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/billing/checkout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/plaid/items")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(
            "/api/account/deletion/code", new RequestDeletionCodeRequest(email))).StatusCode);

        var restore = await client.PostAsync("/api/account/restore", null);

        Assert.Equal(HttpStatusCode.NoContent, restore.StatusCode);
        Assert.Null((await FindAsync(userId))!.DeletionRequestedAt);
        Assert.Null((await client.GetFromJsonAsync<MeResponse>("/api/auth/me"))!.DeletionScheduledFor);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/transactions")).StatusCode);
    }

    [Fact]
    public async Task ExpiredTrial_CanStillDelete()
    {
        var (userId, email) = await SeedUserAsync(dateEntered: DateTime.UtcNow.AddDays(-30));
        var client = await SignedInAsync(email);

        var response = await ConfirmAsync(client, email);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull((await FindAsync(userId))!.DeletionRequestedAt);
    }

    [Fact]
    public async Task Purge_RemovesOnlyDueAccounts_WithAllTheirRows()
    {
        var now = DateTime.UtcNow;
        var (dueId, _) = await SeedUserAsync(deletionRequestedAt: now.AddDays(-31));
        var (recentId, _) = await SeedUserAsync(deletionRequestedAt: now.AddDays(-10));
        var (keptId, _) = await SeedUserAsync();
        var (adminId, _) = await SeedUserAsync(role: UserRole.Admin);
        foreach (var id in new[] { dueId, recentId, keptId })
        {
            await SeedOwnedRowsAsync(id, adminId);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountDeletionService>().PurgeDueAsync(now, CancellationToken.None);
        }

        using var check = _factory.Services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Users.AnyAsync(user => user.Id == dueId));
        Assert.False(await db.Transactions.AnyAsync(row => row.UserId == dueId));
        Assert.False(await db.Accounts.AnyAsync(row => row.UserId == dueId));
        Assert.False(await db.RefreshTokens.AnyAsync(row => row.UserId == dueId));
        Assert.False(await db.UserSessions.AnyAsync(row => row.UserId == dueId));
        Assert.False(await db.LoginChallenges.AnyAsync(row => row.UserId == dueId));
        Assert.False(await db.AiRecommendations.AnyAsync(row => row.UserId == dueId));
        Assert.False(await db.AdminAuditEntries.AnyAsync(row => row.TargetUserId == dueId));
        Assert.True(await db.AdminAuditEntries.AnyAsync(row => row.AdminId == adminId && row.TargetUserId == null));

        foreach (var id in new[] { recentId, keptId })
        {
            Assert.True(await db.Users.AnyAsync(user => user.Id == id));
            Assert.Equal(1, await db.Transactions.CountAsync(row => row.UserId == id));
            Assert.Equal(1, await db.Accounts.CountAsync(row => row.UserId == id));
            Assert.Equal(1, await db.RefreshTokens.CountAsync(row => row.UserId == id));
            Assert.Equal(1, await db.AdminAuditEntries.CountAsync(row => row.TargetUserId == id));
        }
    }

    [Theory]
    [InlineData(nameof(AccountController.RequestDeletionCode), AuthSecurityExtensions.ResendLoginCodeRateLimitPolicy)]
    [InlineData(nameof(AccountController.ConfirmDeletion), AuthSecurityExtensions.VerifyLoginCodeRateLimitPolicy)]
    public void CodeEndpoints_AreRateLimited(string action, string policy)
    {
        var endpoint = _factory.Services.GetRequiredService<IEnumerable<EndpointDataSource>>()
            .SelectMany(source => source.Endpoints)
            .Single(candidate => candidate.Metadata.GetMetadata<ControllerActionDescriptor>() is { } descriptor
                && descriptor.ControllerTypeInfo.AsType() == typeof(AccountController)
                && descriptor.ActionName == action);

        Assert.Equal(policy, endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);
    }

    private static string NewCustomerId() => $"cus_{Guid.NewGuid():N}";

    /// <summary>"name=value" for one cookie out of the Set-Cookie headers.</summary>
    private static string CookieFrom(IEnumerable<string> setCookies, string name) =>
        setCookies.Single(header => header.StartsWith(name + "=", StringComparison.Ordinal)).Split(';')[0];

    private async Task<DeletionCodeResponse> RequestCodeAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync("/api/account/deletion/code", new RequestDeletionCodeRequest(email));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<DeletionCodeResponse>())!;
    }

    private async Task<HttpResponseMessage> ConfirmAsync(HttpClient client, string email)
    {
        var challenge = await RequestCodeAsync(client, email);
        var code = CapturingEmailSender.CodeFrom(_factory.Emails.LastTo(email));
        return await client.PostAsJsonAsync("/api/account/deletion", new ConfirmDeletionRequest(challenge.ChallengeId, code));
    }

    private async Task<(Guid Id, string Email)> SeedUserAsync(
        UserRole role = UserRole.User,
        string? customerId = null,
        string? subscriptionStatus = null,
        DateTime? dateEntered = null,
        DateTime? deletionRequestedAt = null)
    {
        var email = $"delete.{Guid.NewGuid():N}@example.com";
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var user = new User
        {
            Email = email,
            Name = "Delete Tester",
            EmailVerifiedAt = DateTime.UtcNow,
            Role = role,
            StripeCustomerId = customerId,
            SubscriptionStatus = subscriptionStatus,
            DateEntered = dateEntered ?? DateTime.UtcNow,
            DeletionRequestedAt = deletionRequestedAt,
        };
        user.PasswordHash = hasher.HashPassword(user, Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user.Id, email);
    }

    /// <summary>A linked bank with one account. Returns the plaintext access token Plaid would be asked to remove.</summary>
    private async Task<string> SeedPlaidItemAsync(Guid userId)
    {
        var accessToken = $"access-sandbox-{Guid.NewGuid():N}";
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var protector = scope.ServiceProvider.GetRequiredService<AccessTokenProtector>();
        var item = new PlaidItem
        {
            UserId = userId,
            ItemId = $"item-{Guid.NewGuid():N}",
            EncryptedAccessToken = protector.Protect(accessToken, userId),
        };
        db.PlaidItems.Add(item);
        db.Accounts.Add(new Account { UserId = userId, Name = "Checking", PlaidItemId = item.Id });
        await db.SaveChangesAsync();
        return accessToken;
    }

    /// <summary>One row in each table a user owns, plus an admin audit entry about them.</summary>
    private async Task SeedOwnedRowsAsync(Guid userId, Guid adminId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = new Account { UserId = userId, Name = "Statement account" };
        db.Accounts.Add(account);
        db.Transactions.Add(new Transaction
        {
            UserId = userId,
            AccountId = account.Id,
            Source = TransactionSource.PdfUpload,
            Date = DateOnly.FromDateTime(DateTime.UtcNow),
            Description = "Coffee",
            Amount = -4.50m,
        });
        var session = new UserSession { UserId = userId, StartedAt = DateTime.UtcNow, LastSeenAt = DateTime.UtcNow };
        db.UserSessions.Add(session);
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = userId,
            TokenHash = Guid.NewGuid().ToString("N"),
            ExpiresAt = DateTime.UtcNow.AddDays(7),
        });
        db.LoginChallenges.Add(new LoginChallenge { UserId = userId, CodeHash = "x", ExpiresAt = DateTime.UtcNow });
        db.AiRecommendations.Add(new AiRecommendation { UserId = userId, PayloadSha256 = "x", PromptVersion = "v1", TipsJson = "[]" });
        db.AdminAuditEntries.Add(new AdminAuditEntry { AdminId = adminId, TargetUserId = userId, Action = AdminAction.Deactivate });
        await db.SaveChangesAsync();
    }

    private async Task<User?> FindAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Id == id);
    }

    /// <summary>Password login, plus the emailed code.</summary>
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
