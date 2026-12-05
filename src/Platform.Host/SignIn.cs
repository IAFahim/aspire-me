using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.Net.Http.Headers;

namespace Platform.Host;

/// <summary>
/// One way in for the whole platform (docs/services/PLAN.md section 5). The CLI sends the operator key as a Bearer
/// token. The browser trades the key once for a random session token in an HttpOnly, SameSite=Strict cookie; the
/// server keeps only the token's SHA-256, in memory, so signing out revokes it and a restart signs everyone out.
/// Keys and tokens are compared as SHA-256 digests in fixed time and never logged.
/// </summary>
internal sealed class PlatformSignIn(byte[] keyDigest, TimeProvider time)
{
    public const string ApiKeyConfig = "Platform:ApiKey";
    public const string CookieName = "plat_session";
    public const string SignInRateLimit = "sign-in";
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(12);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _sessions = new(StringComparer.Ordinal);

    public bool IsOperatorKey(string? candidate) =>
        !string.IsNullOrEmpty(candidate) && CryptographicOperations.FixedTimeEquals(Digest(candidate), keyDigest);

    public string StartSession()
    {
        var token = Base64Url(RandomNumberGenerator.GetBytes(32));
        var now = time.GetUtcNow();
        _sessions[DigestHex(token)] = now + SessionLifetime;
        foreach (var (digest, expires) in _sessions)
        {
            if (expires <= now)
            {
                _sessions.TryRemove(digest, out _);
            }
        }

        return token;
    }

    public bool IsSession(string? token)
    {
        if (string.IsNullOrEmpty(token) || !_sessions.TryGetValue(DigestHex(token), out var expires))
        {
            return false;
        }

        if (expires > time.GetUtcNow())
        {
            return true;
        }

        _sessions.TryRemove(DigestHex(token), out _);
        return false;
    }

    public void EndSession(string? token)
    {
        if (!string.IsNullOrEmpty(token))
        {
            _sessions.TryRemove(DigestHex(token), out _);
        }
    }

    internal static byte[] Digest(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    private static string DigestHex(string value) => Convert.ToHexStringLower(Digest(value));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public sealed record SignInRequest(string Key);

public sealed record PlatformResponse(IReadOnlyList<string> Modules, string Environment);

internal static class SignInSetup
{
    public static WebApplicationBuilder AddPlatformSignIn(this WebApplicationBuilder builder)
    {
        var key = builder.Configuration[PlatformSignIn.ApiKeyConfig];
        if (string.IsNullOrWhiteSpace(key) || key.Length < 16)
        {
            throw new InvalidOperationException(
                $"Set {PlatformSignIn.ApiKeyConfig.Replace(":", "__")} to an operator key of at least 16 characters. " +
                "Under Aspire it is generated for you (parameter platform-api-key).");
        }

        builder.Services.AddSingleton(sp => new PlatformSignIn(PlatformSignIn.Digest(key), TimeProvider.System));
        builder.Services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(PlatformSignIn.SignInRateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
        builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, HostJson.Default));
        return builder;
    }

    /// <summary>
    /// Everything under /api needs the operator key (Bearer) or a session cookie, except signing in. A cookie-signed
    /// request that changes something must also come from this site's own pages (Origin check), on top of
    /// SameSite=Strict. Answers 401 JSON, never a redirect, so the web app's fetch calls see it.
    /// </summary>
    public static RouteGroupBuilder MapPlatformApi(this WebApplication app)
    {
        app.UseWhen(http => http.Request.Path.StartsWithSegments("/api"), branch => branch.Use(async (http, next) =>
        {
            if (IsSignInRequest(http.Request) || IsAllowed(http))
            {
                await next(http);
                return;
            }

            http.Response.Headers[HeaderNames.WWWAuthenticate] = "Bearer";
            await TypedResults.Problem(
                title: "Sign in first",
                detail: "Send the operator key as 'Authorization: Bearer <key>' (CLI: set PLAT_KEY), or sign in on the web page.",
                statusCode: StatusCodes.Status401Unauthorized).ExecuteAsync(http);
        }));

        var api = app.MapGroup("/api");

        api.MapPost("/session", (SignInRequest request, PlatformSignIn signIn, HttpContext http) =>
        {
            if (!signIn.IsOperatorKey(request.Key))
            {
                return Results.Problem(title: "That key is not the operator key", detail: "Check PLAT_KEY or the platform-api-key parameter.",
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            http.Response.Cookies.Append(PlatformSignIn.CookieName, signIn.StartSession(), new CookieOptions
            {
                HttpOnly = true,
                SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict,
                Secure = http.Request.IsHttps,
                Path = "/api",
                MaxAge = PlatformSignIn.SessionLifetime,
                IsEssential = true,
            });
            return Results.NoContent();
        }).RequireRateLimiting(PlatformSignIn.SignInRateLimit);

        api.MapDelete("/session", (PlatformSignIn signIn, HttpContext http) =>
        {
            signIn.EndSession(http.Request.Cookies[PlatformSignIn.CookieName]);
            http.Response.Cookies.Delete(PlatformSignIn.CookieName, new CookieOptions { Path = "/api" });
            return TypedResults.NoContent();
        });

        // Which modules this process runs (Platform:Modules), so the web app shows only those.
        api.MapGet("/platform", (IEnumerable<Platform.Modules.ModuleInfo> modules, IHostEnvironment env) =>
            TypedResults.Ok(new PlatformResponse(modules.Select(m => m.Name).ToList(), env.EnvironmentName)));

        // An /api path no module maps is a JSON 404, never the web app's index.html.
        app.MapFallback("/api/{**path}", () => TypedResults.Problem(title: "No such API route", statusCode: StatusCodes.Status404NotFound));

        return api;
    }

    private static bool IsSignInRequest(HttpRequest request) =>
        HttpMethods.IsPost(request.Method) && request.Path.Equals("/api/session", StringComparison.OrdinalIgnoreCase);

    private static bool IsAllowed(HttpContext http)
    {
        var signIn = http.RequestServices.GetRequiredService<PlatformSignIn>();
        var authorization = http.Request.Headers.Authorization.ToString();
        if (authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return signIn.IsOperatorKey(authorization["Bearer ".Length..].Trim());
        }

        if (!signIn.IsSession(http.Request.Cookies[PlatformSignIn.CookieName]))
        {
            return false;
        }

        var method = http.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
        {
            return true;
        }

        // Compare the authority only: behind a TLS proxy the scheme the host sees can differ from the browser's.
        return Uri.TryCreate(http.Request.Headers.Origin.ToString(), UriKind.Absolute, out var origin)
               && string.Equals(origin.Authority, http.Request.Host.Value, StringComparison.OrdinalIgnoreCase);
    }
}

[System.Text.Json.Serialization.JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
[System.Text.Json.Serialization.JsonSerializable(typeof(SignInRequest))]
[System.Text.Json.Serialization.JsonSerializable(typeof(PlatformResponse))]
internal sealed partial class HostJson : System.Text.Json.Serialization.JsonSerializerContext;
