using System.Net;
using System.Security.Cryptography;
using System.Text;
using backend.Services;
using Microsoft.Extensions.Options;

namespace backend.Extensions;

public static class EdgeClientIpExtensions
{
    public const string SecretHeader = "X-Edge-Secret";
    public const string ClientIpHeader = "X-Edge-Client-Ip";

    /// <summary>
    /// Behind the Vercel edge, X-Forwarded-For holds a Vercel address, so every user would share a
    /// rate-limit bucket. The edge names the real client instead, and that is believed only alongside
    /// the shared secret: the Funnel URL is public, so anyone could send the client header. Runs after
    /// UseForwardedHeaders so it overrides the edge address. Both headers are dropped either way.
    /// </summary>
    public static IApplicationBuilder UseEdgeClientIp(this IApplicationBuilder app)
    {
        var expected = Encoding.UTF8.GetBytes(
            app.ApplicationServices.GetRequiredService<IOptions<ProxyOptions>>().Value.EdgeSecret);

        return app.Use((context, next) =>
        {
            var headers = context.Request.Headers;
            if (expected.Length > 0
                && CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(headers[SecretHeader].ToString()), expected)
                && IPAddress.TryParse(headers[ClientIpHeader].ToString(), out var clientIp))
            {
                context.Connection.RemoteIpAddress = clientIp;
            }

            headers.Remove(SecretHeader);
            headers.Remove(ClientIpHeader);
            return next();
        });
    }
}
