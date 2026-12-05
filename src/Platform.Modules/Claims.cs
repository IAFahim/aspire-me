using System.Collections.Immutable;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Platform.Core;

namespace Platform.Modules;

public static class PlatformClaims
{
    public const string Scheme = "Platform";
    public const string Operator = "operator";
    public const string Kind = "token_kind";
    public const string KindOperator = "operator";
    public const string KindSession = "session";
    public const string KindAgent = "agent";
    public const string AgentPolicy = "agent";

    public static Caller ToCaller(this ClaimsPrincipal user) => new(
        user.Identity?.Name ?? "",
        [.. user.FindAll(ClaimTypes.Role).Select(c => c.Value)],
        user.HasClaim(Operator, "true"));

    public static Caller Caller(this HttpContext http) => http.User.ToCaller();
}

public sealed class HttpCallerSource(IHttpContextAccessor accessor) : ICallerSource
{
    public Caller Current => accessor.HttpContext?.User.ToCaller() ?? new Caller("", ImmutableArray<string>.Empty, false);
}
