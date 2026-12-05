using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Platform.Modules;

namespace Platform.Host;

internal sealed class PlatformAuth(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    Tokens tokens,
    Lookup lookup,
    IServiceProvider services) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SessionId = "sid";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var bearer = Bearer(Request);
        if (bearer is not null)
        {
            return await FromBearer(bearer);
        }

        var cookie = Request.Cookies[Tokens.CookieName];
        return cookie is null ? AuthenticateResult.NoResult() : await FromCookie(cookie);
    }

    async Task<AuthenticateResult> FromCookie(string cookie)
    {
        var session = tokens.Find(cookie);
        if (session is null || !Origins.SafeOrSameSite(Context))
        {
            return AuthenticateResult.Fail("No valid session.");
        }

        return await Success(session.Account, session.IsOperator, PlatformClaims.KindSession, cookie);
    }

    async Task<AuthenticateResult> FromBearer(string token)
    {
        if (tokens.IsOperatorKey(token))
        {
            return await Success("operator", true, PlatformClaims.KindOperator, token);
        }

        if (tokens.Find(token) is { } session)
        {
            return await Success(session.Account, session.IsOperator, PlatformClaims.KindSession, token);
        }

        return await FromAgent(token);
    }

    async Task<AuthenticateResult> FromAgent(string token)
    {
        var agents = services.GetService<IAgentTokens>();
        var agent = agents is null ? null : await agents.Find(Tokens.DigestHex(token), Context.RequestAborted);
        return agent is null || agent.Expires <= TimeProvider.System.GetUtcNow()
            ? AuthenticateResult.Fail("Unknown token.")
            : await Success(agent.Account, false, PlatformClaims.KindAgent, token);
    }

    async Task<AuthenticateResult> Success(string account, bool isOperator, string kind, string token)
    {
        var roles = isOperator ? [] : await lookup.Roles(account, Context.RequestAborted);
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, account),
            new(PlatformClaims.Kind, kind),
            new(PlatformClaims.Operator, isOperator ? "true" : "false"),
            new(SessionId, Tokens.DigestHex(token)),
        };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, PlatformClaims.Scheme));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, PlatformClaims.Scheme));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers[HeaderNames.WWWAuthenticate] = "Bearer";
        await TypedResults.Problem(
            title: "Sign in first",
            detail: "Send 'Authorization: Bearer <token>' (CLI: PLAT_KEY or plat login), or sign in on the web page.",
            statusCode: StatusCodes.Status401Unauthorized).ExecuteAsync(Context);
    }

    protected override async Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        await TypedResults.Problem(title: "Not allowed", statusCode: StatusCodes.Status403Forbidden).ExecuteAsync(Context);

    static string? Bearer(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : null;
    }
}

internal static class Origins
{
    public static bool SafeOrSameSite(HttpContext http) =>
        IsSafe(http.Request.Method) || SameOrigin(http);

    public static bool SameOrigin(HttpContext http) =>
        Uri.TryCreate(http.Request.Headers.Origin.ToString(), UriKind.Absolute, out var origin)
        && string.Equals(origin.Authority, http.Request.Host.Value, StringComparison.OrdinalIgnoreCase);

    public static bool ForeignOrigin(HttpContext http) =>
        !string.IsNullOrEmpty(http.Request.Headers.Origin.ToString()) && !SameOrigin(http);

    static bool IsSafe(string method) => HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
}
