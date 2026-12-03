using System.Globalization;
using backend.DTOs;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace backend.Controllers;

/// <summary>
/// Which build is running, for anyone, signed in or not: the public /version page compares it with the web
/// build, and a deploy smoke test can curl it. The version is the commit time in UTC, so it rises with every
/// merge and a Vercel build and a Pi build of the same commit agree.
/// </summary>
[ApiController]
[Route("api/version")]
[AllowAnonymous]
public sealed class VersionController(IOptions<BuildOptions> build) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<VersionResponse>(StatusCodes.Status200OK)]
    public ActionResult<VersionResponse> Get()
    {
        var options = build.Value;
        if (options.Commit.Length == 0 || options.CommittedAt.Length == 0)
        {
            return Ok(new VersionResponse(BuildOptions.Dev, BuildOptions.Dev, null));
        }

        var committedAt = DateTimeOffset.Parse(options.CommittedAt, CultureInfo.InvariantCulture).ToUniversalTime();
        return Ok(new VersionResponse(
            committedAt.ToString("yyyy.MM.dd.HHmm", CultureInfo.InvariantCulture),
            options.Commit,
            committedAt));
    }
}
