using Microsoft.AspNetCore.Hosting;

namespace backend.Tests;

/*
 * Test cases:
 * 1. A preflight from the configured frontend origin is allowed, with credentials.
 * 2. A preflight from any other origin gets no CORS headers, so the browser blocks it.
 */
public sealed class CorsTests
{
    private const string FrontendOrigin = "https://vaultbudgetai.vercel.app";

    [Fact]
    public async Task Preflight_FromFrontendOrigin_IsAllowedWithCredentials()
    {
        await using var factory = new ProductionCorsWebApplicationFactory();
        var response = await factory.CreateClient().SendAsync(Preflight(FrontendOrigin));

        Assert.Equal(FrontendOrigin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Equal("true", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Credentials")));
    }

    [Theory]
    [InlineData("https://attacker.example")]
    [InlineData("https://vaultbudgetai.vercel.app.attacker.example")]
    [InlineData("http://localhost:5173")]
    public async Task Preflight_FromOtherOrigin_GetsNoCorsHeaders(string origin)
    {
        await using var factory = new ProductionCorsWebApplicationFactory();
        var response = await factory.CreateClient().SendAsync(Preflight(origin));

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    private static HttpRequestMessage Preflight(string origin)
    {
        var request = new HttpRequestMessage(HttpMethod.Options, "/api/auth/login");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "content-type");
        return request;
    }

    /// <summary>
    /// Same origin list as compose.yaml: both appsettings slots replaced by the frontend URL.
    /// UseSetting, not ExtraConfig: Program.cs reads the origins before Build(), and test
    /// ConfigureAppConfiguration sources only arrive after that. Env vars in production load first.
    /// </summary>
    private sealed class ProductionCorsWebApplicationFactory : AuthWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("Cors:AllowedOrigins:0", FrontendOrigin);
            builder.UseSetting("Cors:AllowedOrigins:1", FrontendOrigin);
        }
    }
}
