using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace backend.Services;

/// <summary>
/// Checks the blog pipeline's key. An authorization filter, so it runs before model binding: a caller without the
/// key gets 401 (or 404 when no key is configured) and its body is never read or validated.
/// </summary>
public sealed class BlogIngestKeyFilter(IOptions<BlogIngestOptions> options) : IAuthorizationFilter
{
    public const string KeyHeader = "X-Blog-Ingest-Key";

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (!options.Value.IsConfigured)
        {
            context.Result = new NotFoundResult();
            return;
        }

        var presented = context.HttpContext.Request.Headers[KeyHeader].ToString();
        if (!KeyMatches(presented, options.Value.ApiKey))
        {
            context.Result = new UnauthorizedResult();
        }
    }

    /// <summary>Hashing first makes both sides the same length, so the comparison leaks neither content nor length.</summary>
    private static bool KeyMatches(string presented, string expected) =>
        presented.Length > 0
        && CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(presented)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
}
