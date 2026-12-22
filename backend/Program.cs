using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using backend.Data;
using backend.Extensions;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddOptions<ProxyOptions>()
    .Bind(builder.Configuration.GetSection(ProxyOptions.SectionName))
    .Validate(
        options => options.KnownNetworks.All(network => System.Net.IPNetwork.TryParse(network, out _)),
        "Proxy:KnownNetworks must be CIDR ranges such as 10.0.0.0/8.")
    .Validate(
        options => options.EdgeSecret.Length == 0 || options.EdgeSecret.Length >= 32,
        "Proxy:EdgeSecret must be empty or at least 32 characters.")
    .ValidateOnStart();

builder.Services
    .AddOptions<BuildOptions>()
    .Bind(builder.Configuration.GetSection(BuildOptions.SectionName))
    .Validate(
        options => BuildOptions.IsValidTime(options.CommittedAt),
        "Build:CommittedAt must be empty or an ISO 8601 time such as 2026-12-02T20:23:13-06:00.")
    .ValidateOnStart();

// Reverse proxies (Tailscale Funnel, Vercel rewrite) terminate TLS, so honour the forwarded headers,
// but only from the configured proxy ranges. Trusting every peer would let a client spoof its IP.
builder.Services.AddOptions<ForwardedHeadersOptions>()
    .Configure<IOptions<ProxyOptions>>((options, proxy) =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        foreach (var network in proxy.Value.KnownNetworks)
        {
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        }
    });

builder.Services.AddDbContext<backend.Data.AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// Deny-by-default gates, in order: a pending deletion locks the account ([AllowWhileDeletionPending] exempts),
// then the paywall ([AllowWithoutSubscription] exempts).
builder.Services.AddControllers(options =>
{
    options.Filters.Add<DeletionPendingGateFilter>();
    options.Filters.Add<SubscriptionGateFilter>();
    options.Conventions.Add(new SubscriptionGateConvention());
});
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DbExceptionHandler>();
builder.Services.AddOpenApi();
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddAuthSecurity(builder.Configuration);
builder.Services.AddEmail(builder.Configuration);
builder.Services.AddHostValidation();
builder.Services.AddAdminAccess(builder.Configuration);
builder.Services.AddPlaid(builder.Configuration);
builder.Services.AddAiAdvisor(builder.Configuration);
builder.Services.AddGoogleSignIn(builder.Configuration);
builder.Services.AddBilling(builder.Configuration);
builder.Services.AddAccountDeletion(builder.Configuration);
builder.Services.AddBlog(builder.Configuration);

builder.Services
    .AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .Validate(
        options => !string.IsNullOrWhiteSpace(options.Key) && options.Key.Length >= 32,
        "Jwt:Key must be at least 32 characters. Set it in appsettings.Development.json.")
    .Validate(
        options => options.IdleTimeoutMinutes >= options.ExpiresMinutes,
        "Jwt:IdleTimeoutMinutes must not be shorter than Jwt:ExpiresMinutes, or an access token could outlive an idle session.")
    .ValidateOnStart();

builder.Services.AddSingleton<TokenProvider>();
builder.Services.AddScoped<RefreshTokenService>();
builder.Services.AddScoped<EmailVerificationService>();
builder.Services.AddScoped<PasswordResetService>();
builder.Services.AddScoped<LoginCodeService>();
builder.Services.AddScoped<LedgerSeeder>();
builder.Services.AddScoped<AiPayloadBuilder>();
builder.Services.AddScoped<HealthScoreService>();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

// Bind bearer validation to the same JwtOptions used by TokenProvider (critical for tests).
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((bearerOptions, jwtAccessor) =>
    {
        var jwt = jwtAccessor.Value;
        bearerOptions.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
        };

        // Prefer Authorization: Bearer (handled after this event); else use HttpOnly cookie.
        bearerOptions.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                if (!string.IsNullOrEmpty(context.Request.Headers.Authorization))
                {
                    return Task.CompletedTask;
                }

                if (context.Request.Cookies.TryGetValue(AuthCookie.AccessTokenName, out var cookieToken)
                    && !string.IsNullOrWhiteSpace(cookieToken))
                {
                    context.Token = cookieToken;
                }

                return Task.CompletedTask;
            },

            // A signed token outlives deactivation, so confirm the account on every request.
            // Fails closed: a missing user or bad subject is a 401, and a lookup error never lets the request through.
            OnTokenValidated = async context =>
            {
                var subject = context.Principal?.FindFirstValue(JwtRegisteredClaimNames.Sub)
                    ?? context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);

                if (!Guid.TryParse(subject, out var userId))
                {
                    context.Fail("Invalid subject.");
                    return;
                }

                var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                var account = await db.Users
                    .AsNoTracking()
                    .Where(user => user.Id == userId)
                    .Select(user => new { user.IsActive, user.DeletionRequestedAt })
                    .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

                if (account?.IsActive != true)
                {
                    context.Fail("Account is inactive.");
                    return;
                }

                var sessionClaim = context.Principal?.FindFirstValue(TokenProvider.SessionIdClaim);

                // Requesting deletion ends every session, but an access token outlives its session. While deletion
                // is pending only a session started afterwards counts, so restoring takes a fresh sign-in.
                if (account.DeletionRequestedAt is not null
                    && (!Guid.TryParse(sessionClaim, out var pendingSessionId)
                        || !await db.UserSessions.AsNoTracking().AnyAsync(
                            session => session.Id == pendingSessionId && session.UserId == userId && session.EndedAt == null,
                            context.HttpContext.RequestAborted)))
                {
                    context.Fail("Session ended by account deletion.");
                    return;
                }

                // Activity for the idle timeout. A failed write must not refuse an otherwise valid request.
                // A tab asking whether the session went idle is not activity, or checking would prevent sign-out.
                // The header can only make the caller's own session less alive, so trusting it is safe.
                var isIdleCheck = context.Request.Headers.ContainsKey(RefreshTokenService.IdleCheckHeader);
                if (!isIdleCheck && Guid.TryParse(sessionClaim, out var sessionId))
                {
                    try
                    {
                        await context.HttpContext.RequestServices.GetRequiredService<RefreshTokenService>()
                            .TouchAsync(sessionId, DateTime.UtcNow, context.HttpContext.RequestAborted);
                    }
                    catch (Exception exception) when (exception is DbUpdateException or OperationCanceledException)
                    {
                        context.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>()
                            .LogWarning(exception, "Could not record session activity");
                    }
                }
            },
        };
    });

builder.Services.AddAuthorization(options =>
    options.AddPolicy(AuthSecurityExtensions.VerifiedEmailPolicy, policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim(TokenProvider.EmailVerifiedClaim, "true")));

var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:5173", "http://127.0.0.1:5173"];

const string frontendCorsPolicy = "Frontend";
builder.Services.AddCors(options =>
{
    options.AddPolicy(frontendCorsPolicy, policy =>
        policy.WithOrigins(corsOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials());
});

var app = builder.Build();

// Outermost, so an exception anywhere below is logged and answered with a generic 500.
app.UseExceptionHandler();
app.UseForwardedHeaders();
app.UseEdgeClientIp();
app.UseSecurityHeaders();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseCors(frontendCorsPolicy);
if (app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/health", (IOptions<BuildOptions> build) => Results.Ok(new
{
    status = "ok",
    commit = build.Value.Commit.Length == 0 ? BuildOptions.Dev : build.Value.Commit,
}));

app.Run();

// Exposes Program to WebApplicationFactory for integration tests.
public partial class Program;
