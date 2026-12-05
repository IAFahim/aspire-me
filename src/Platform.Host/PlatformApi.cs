using System.Collections.Immutable;
using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Caching.Hybrid;
using Platform.Modules;

namespace Platform.Host;

public sealed record SignInRequest(string? Key = null, string? Account = null, string? Password = null, bool Cookie = true);

public sealed record SignInMethods(bool Key, bool Password);

public sealed record SignedIn(string Account, bool Operator, string? Token);

public sealed record TokenRequest(string Label, int Days = 30);

public sealed record IssuedToken(string Account, string Label, DateTimeOffset Expires, string Token);

internal static class PlatformApi
{
    public const string SignInRateLimit = "sign-in";

    public static WebApplicationBuilder AddPlatformApi(this WebApplicationBuilder builder)
    {
        var key = builder.Configuration[Tokens.ApiKeyConfig];
        if (string.IsNullOrWhiteSpace(key) || key.Length < 16)
        {
            throw new InvalidOperationException(
                "Set Platform__ApiKey to an operator key of at least 16 characters. Under Aspire it is generated for you (parameter platform-api-key).");
        }

        var services = builder.Services;
        services.AddSingleton(new Tokens(Tokens.Digest(key), TimeProvider.System));
        services.AddSingleton(TimeProvider.System);
        services.AddHybridCache();
        services.AddSingleton<Lookup>();
        services.AddSingleton<Visibility>();
        services.AddSingleton<EventHub>();
        services.AddSingleton<Platform.Core.IChanges>(sp => sp.GetRequiredService<EventHub>());
        services.AddHttpContextAccessor();
        services.AddSingleton<Platform.Core.ICallerSource, HttpCallerSource>();
        services.AddSingleton<Platform.Core.IClock, SystemClock>();
        services.AddSingleton<Platform.Core.IIds, SystemIds>();
        services.AddAuthentication(PlatformClaims.Scheme).AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, PlatformAuth>(PlatformClaims.Scheme, null);
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder(PlatformClaims.Scheme).RequireAuthenticatedUser().Build())
            .AddPolicy(PlatformClaims.AgentPolicy, p => p.AddAuthenticationSchemes(PlatformClaims.Scheme).RequireAuthenticatedUser()
                .RequireAssertion(c => !c.User.HasClaim(PlatformClaims.Operator, "true")));
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(SignInRateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
        services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, HostJson.Default));
        return builder;
    }

    public static RouteGroupBuilder MapPlatformApi(this WebApplication app)
    {
        var api = app.MapGroup("/api");
        api.MapGet("/sign-in", (IServiceProvider services) => new SignInMethods(true, services.GetService<IIdentityProvider>() is not null)).AllowAnonymous();
        api.MapPost("/session", SignIn).AllowAnonymous().RequireRateLimiting(SignInRateLimit);
        api.MapDelete("/session", SignOut);
        api.MapGet("/platform", (Visibility visibility, ClaimsPrincipal user, CancellationToken ct) => visibility.For(user, ct));
        api.MapGet("/events", Events);
        api.MapPost("/tokens", IssueToken);
        api.MapDelete("/tokens/{label}", RevokeToken);
        app.MapFallback("/api/{**path}", (HttpContext http) => TypedResults.Problem(title: "No such API route", statusCode: StatusCodes.Status404NotFound).ExecuteAsync(http));
        return api;
    }

    static async Task<IResult> SignIn(SignInRequest request, Tokens tokens, Lookup lookup, IServiceProvider services, HttpContext http, CancellationToken ct)
    {
        if (Origins.ForeignOrigin(http))
        {
            return TypedResults.Problem(title: "Sign in from this site's own page.", statusCode: StatusCodes.Status403Forbidden);
        }

        tokens.End(http.Request.Cookies[Tokens.CookieName]);
        var who = await Verify(request, tokens, services.GetService<IIdentityProvider>(), ct);
        return who is null ? Refused() : Start(who.Value, request.Cookie, tokens, http);
    }

    static async Task<(string Account, bool Operator)?> Verify(SignInRequest request, Tokens tokens, IIdentityProvider? provider, CancellationToken ct)
    {
        if (request.Key is not null)
        {
            return tokens.IsOperatorKey(request.Key) ? ("operator", true) : null;
        }

        var ok = provider is not null && request is { Account: { } account, Password: { } password } && await provider.SignIn(Canonical(account), password, ct);
        return ok ? (Canonical(request.Account!), false) : null;
    }

    public static string Canonical(string account) => account.Trim().ToLowerInvariant();

    static IResult Start((string Account, bool Operator) who, bool cookie, Tokens tokens, HttpContext http)
    {
        var token = tokens.Start(who.Account, who.Operator);
        if (!cookie)
        {
            return TypedResults.Ok(new SignedIn(who.Account, who.Operator, token));
        }

        http.Response.Cookies.Append(Tokens.CookieName, token, new CookieOptions
        {
            HttpOnly = true,
            SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict,
            Secure = http.Request.IsHttps,
            Path = "/api",
            MaxAge = Tokens.SessionLifetime,
            IsEssential = true,
        });
        return TypedResults.Ok(new SignedIn(who.Account, who.Operator, null));
    }

    static IResult Refused() => TypedResults.Problem(
        title: "Sign-in failed",
        detail: "The key, account or password is wrong, or the account cannot sign in.",
        statusCode: StatusCodes.Status401Unauthorized);

    static IResult SignOut(Tokens tokens, EventHub hub, HttpContext http)
    {
        var token = http.Request.Cookies[Tokens.CookieName];
        tokens.End(token);
        hub.EndSession(http.User.FindFirstValue(PlatformAuth.SessionId) ?? "");
        http.Response.Cookies.Delete(Tokens.CookieName, new CookieOptions { Path = "/api" });
        return TypedResults.NoContent();
    }

    static IResult Events(EventHub hub, Visibility visibility, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers["X-Accel-Buffering"] = "no";
        return TypedResults.ServerSentEvents(EventStream.Run(hub, visibility, http.User, ct));
    }

    static async Task<IResult> IssueToken(TokenRequest request, IServiceProvider services, ClaimsPrincipal user, TimeProvider time, CancellationToken ct)
    {
        var agents = services.GetService<IAgentTokens>();
        if (agents is null || !user.HasClaim(PlatformClaims.Kind, PlatformClaims.KindSession) || user.HasClaim(PlatformClaims.Operator, "true"))
        {
            return TypedResults.Problem(title: "Agent tokens need a signed-in account and the directory.", statusCode: StatusCodes.Status403Forbidden);
        }

        var token = Tokens.NewToken();
        var issued = new AgentToken(user.Identity!.Name!, request.Label, time.GetUtcNow().AddDays(Math.Clamp(request.Days, 1, 90)));
        await agents.Issue(Tokens.DigestHex(token), issued, ct);
        return TypedResults.Ok(new IssuedToken(issued.Account, issued.Label, issued.Expires, token));
    }

    static async Task<IResult> RevokeToken(string label, IServiceProvider services, ClaimsPrincipal user, CancellationToken ct)
    {
        var agents = services.GetService<IAgentTokens>();
        var removed = agents is null ? 0 : await agents.Revoke(user.Identity!.Name!, label, ct);
        return removed == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
    }
}

internal sealed class SystemClock(TimeProvider time) : Platform.Core.IClock
{
    public DateTimeOffset Now => time.GetUtcNow();
}

internal sealed class SystemIds : Platform.Core.IIds
{
    public Guid Next() => Guid.CreateVersion7();
}

[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(SignInRequest))]
[JsonSerializable(typeof(SignInMethods))]
[JsonSerializable(typeof(SignedIn))]
[JsonSerializable(typeof(TokenRequest))]
[JsonSerializable(typeof(IssuedToken))]
[JsonSerializable(typeof(PlatformView))]
[JsonSerializable(typeof(Hint))]
internal sealed partial class HostJson : JsonSerializerContext;
