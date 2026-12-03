using System.Net;
using System.Net.Http.Json;
using backend.DTOs;

namespace backend.Tests;

/*
 * Test cases:
 * 1. Without build values, anyone (no session) gets 200 and "dev".
 * 2. With build values, the version is the commit time in UTC as yyyy.MM.dd.HHmm, whatever offset it was given in.
 */
public sealed class VersionEndpointTests : IClassFixture<AuthWebApplicationFactory>
{
    private readonly AuthWebApplicationFactory _factory;

    public VersionEndpointTests(AuthWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Version_WithoutBuildValues_IsDev_AndNeedsNoSession()
    {
        var response = await _factory.CreateClient().GetAsync("/api/version");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<VersionResponse>();
        Assert.Equal(new VersionResponse("dev", "dev", null), body);
    }

    [Fact]
    public async Task Version_WithBuildValues_IsCommitTimeInUtc()
    {
        await using var factory = new BuildInfoWebApplicationFactory();
        var client = factory.CreateClient();

        var body = await client.GetFromJsonAsync<VersionResponse>("/api/version");

        Assert.Equal("2026.12.03.0223", body!.Version);
        Assert.Equal("c0a239a1d2e3f4a5b6c7d8e9f0a1b2c3d4e5f6a7", body.Commit);
        Assert.Equal(new DateTimeOffset(2026, 12, 3, 2, 23, 13, TimeSpan.Zero), body.CommittedAt);
    }
}

/// <summary>Build values as CI sets them, with a non-UTC offset so the test proves the conversion.</summary>
public sealed class BuildInfoWebApplicationFactory : AuthWebApplicationFactory
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfig { get; } =
        new Dictionary<string, string?>
        {
            ["Build:Commit"] = "c0a239a1d2e3f4a5b6c7d8e9f0a1b2c3d4e5f6a7",
            ["Build:CommittedAt"] = "2026-12-02T20:23:13-06:00",
        };
}
