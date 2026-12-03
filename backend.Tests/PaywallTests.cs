using System.Net;
using System.Net.Http.Json;
using backend.Data;
using backend.DTOs;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests;

/*
 * Test cases:
 * 1. Inside the 7-day trial a data endpoint answers normally.
 * 2. After the trial an unsubscribed user gets 402 from data endpoints, including Plaid link and sync.
 * 3. After the trial the exempt endpoints still work: /me, listing banks, disconnecting a bank, billing.
 * 4. A subscribed user ("active" or "trialing") past the trial is not gated.
 * 5. An admin past the trial is not gated.
 * 6. The exempt set is exactly the expected list (auth, account deletion, billing, bank list/unlink, admin-only), so a new
 *    endpoint is gated unless someone decides otherwise.
 */
public sealed class PaywallTests : IClassFixture<AuthWebApplicationFactory>
{
    private const string Password = "Password1!";

    private readonly AuthWebApplicationFactory _factory;

    public PaywallTests(AuthWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task InsideTrial_DataEndpoint_Answers()
    {
        var client = await SignedInAsync(await SeedUserAsync(DateTime.UtcNow.AddDays(-6)));

        var response = await client.GetAsync("/api/transactions/summary");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/transactions/summary")]
    [InlineData("GET", "/api/transactions")]
    [InlineData("GET", "/api/transactions/health-score")]
    [InlineData("GET", "/api/statements")]
    [InlineData("GET", "/api/ai/payload-preview")]
    [InlineData("POST", "/api/plaid/link-token")]
    [InlineData("POST", "/api/plaid/items/00000000-0000-0000-0000-000000000001/sync")]
    public async Task AfterTrial_Unsubscribed_DataEndpoints_Return402(string method, string path)
    {
        var client = await SignedInAsync(await SeedUserAsync(DateTime.UtcNow.AddDays(-8)));

        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        Assert.Equal(HttpStatusCode.PaymentRequired, response.StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/auth/me")]
    [InlineData("GET", "/api/plaid/items")]
    [InlineData("DELETE", "/api/plaid/items/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/billing/checkout")]
    [InlineData("POST", "/api/billing/portal")]
    public async Task AfterTrial_ExemptEndpoints_AreNotGated(string method, string path)
    {
        var client = await SignedInAsync(await SeedUserAsync(DateTime.UtcNow.AddDays(-8)));

        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        Assert.NotEqual(HttpStatusCode.PaymentRequired, response.StatusCode);
        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("active")]
    [InlineData("trialing")]
    public async Task AfterTrial_Subscribed_IsNotGated(string status)
    {
        var client = await SignedInAsync(await SeedUserAsync(DateTime.UtcNow.AddDays(-30), subscriptionStatus: status));

        var response = await client.GetAsync("/api/transactions/summary");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AfterTrial_PastDue_IsGated()
    {
        var client = await SignedInAsync(await SeedUserAsync(DateTime.UtcNow.AddDays(-30), subscriptionStatus: "past_due"));

        var response = await client.GetAsync("/api/transactions/summary");

        Assert.Equal(HttpStatusCode.PaymentRequired, response.StatusCode);
    }

    [Fact]
    public async Task AfterTrial_Admin_IsNotGated()
    {
        var client = await SignedInAsync(await SeedUserAsync(DateTime.UtcNow.AddDays(-30), UserRole.Admin));

        var response = await client.GetAsync("/api/transactions/summary");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public void ExemptEndpoints_AreExactlyTheAgreedList()
    {
        var sources = _factory.Services.GetRequiredService<IEnumerable<EndpointDataSource>>();
        var exempt = sources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            // The API's own controllers only; test projects add probe controllers of their own.
            .Where(endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo.Assembly
                == typeof(Program).Assembly)
            .Where(endpoint =>
                endpoint.Metadata.GetMetadata<AllowWithoutSubscriptionAttribute>() is not null
                || endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(endpoint =>
            {
                var action = endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()!;
                return $"{action.ControllerName}.{action.ActionName}";
            })
            .Distinct()
            .Order()
            .ToList();

        var auth = new[]
        {
            "Auth.ForgotPassword", "Auth.GoogleSignIn", "Auth.Login", "Auth.Logout", "Auth.Me", "Auth.Refresh",
            "Auth.Register", "Auth.ResendLoginCode", "Auth.ResendVerification", "Auth.ResetPassword",
            "Auth.VerifyEmail", "Auth.VerifyLoginCode",
        };
        var expected = auth
            .Concat(["Billing.Checkout", "Billing.Portal", "Billing.Webhook", "Plaid.ListItems", "Plaid.Unlink"])
            .Concat(["Account.ConfirmDeletion", "Account.RequestDeletionCode", "Account.Restore"])
            .Concat(["Admin.Activate", "Admin.Deactivate", "Admin.ListErrors", "Admin.ListSessions", "Admin.ListUsers"])
            // Public blog, the admin's draft picker, and the pipeline's key-only draft ingest and topic list.
            .Concat(["Blog.Get", "Blog.List", "AdminBlog.ListDrafts", "AdminBlog.Publish", "AdminBlog.Reject"])
            .Concat(["AdminBlog.ListPublished", "AdminBlog.Unpublish"])
            .Concat(["BlogDraftIngest.Create", "BlogDraftIngest.Topics"])
            // Public build version, for the /version page and deploy smoke tests.
            .Concat(["Version.Get"])
            .Order()
            .ToList();

        Assert.Equal(expected, exempt);
    }

    private async Task<string> SeedUserAsync(
        DateTime dateEntered, UserRole role = UserRole.User, string? subscriptionStatus = null)
    {
        var email = $"paywall.{Guid.NewGuid():N}@example.com";
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var user = new User
        {
            Email = email,
            Name = "Paywall Tester",
            EmailVerifiedAt = DateTime.UtcNow,
            DateEntered = dateEntered,
            Role = role,
            SubscriptionStatus = subscriptionStatus,
        };
        user.PasswordHash = hasher.HashPassword(user, Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return email;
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
