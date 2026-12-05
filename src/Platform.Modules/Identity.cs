using System.Collections.Immutable;
using System.ComponentModel;

namespace Platform.Modules;

[ImmutableObject(true)]
public sealed record Apps(ImmutableArray<string> Modules, string Source)
{
    public static readonly Apps All = new(["*"], "default");

    public bool Allows(string module) => Modules.Contains("*") || Modules.Contains(module);
}

public interface IIdentityProvider
{
    Task<bool> SignIn(string account, string password, CancellationToken ct);

    Task<ImmutableArray<string>> Roles(string account, CancellationToken ct);

    Task<Apps> Apps(string account, CancellationToken ct);
}

public sealed record AgentToken(string Account, string Label, DateTimeOffset Expires);

public interface IAgentTokens
{
    Task<AgentToken?> Find(string digest, CancellationToken ct);

    Task Issue(string digest, AgentToken token, CancellationToken ct);

    Task<int> Revoke(string account, string label, CancellationToken ct);
}


[ImmutableObject(true)]
public sealed record RoleSet(ImmutableArray<string> Names);

public static class IdentityCache
{
    public const string Tag = "identity";
}
