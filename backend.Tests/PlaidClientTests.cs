using System.Net;
using System.Text;
using System.Text.Json;
using backend.Services;
using Microsoft.Extensions.Options;

namespace backend.Tests;

/*
 * Test cases:
 * 1. The link token asks Plaid for 730 days of transaction history, the most Plaid allows.
 */
public sealed class PlaidClientTests
{
    [Fact]
    public async Task CreateLinkToken_RequestsTwoYearsOfHistory()
    {
        var handler = new CapturingHandler("""{"link_token":"link-sandbox-test"}""");
        var client = new PlaidClient(
            new HttpClient(handler) { BaseAddress = new Uri("https://sandbox.plaid.com/") },
            Options.Create(new PlaidOptions { ClientId = "client", Secret = "secret" }));

        var token = await client.CreateLinkTokenAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal("link-sandbox-test", token);
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.Equal(730, body.RootElement.GetProperty("transactions").GetProperty("days_requested").GetInt32());
    }

    private sealed class CapturingHandler(string responseJson) : HttpMessageHandler
    {
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json"),
            };
        }
    }
}
