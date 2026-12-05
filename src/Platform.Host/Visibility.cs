using System.Collections.Immutable;
using System.Security.Claims;
using Platform.Modules;

namespace Platform.Host;

public sealed record Me(string Account, bool Operator, string Kind, ImmutableArray<string> Roles);

public sealed record Hidden(string Module, string Reason, string Source);

public sealed record PlatformView(Me Me, ImmutableArray<string> Modules, ImmutableArray<Hidden> Hidden, bool Directory, string Environment);

internal sealed class Visibility(IEnumerable<ModuleInfo> running, IEnumerable<KnownModule> known, Lookup lookup, IHostEnvironment env)
{
    readonly ImmutableArray<string> runningNames = [.. running.Select(m => m.Name)];
    readonly ImmutableArray<string> knownNames = [.. known.Select(m => m.Name)];

    public async Task<PlatformView> For(ClaimsPrincipal user, CancellationToken ct)
    {
        var me = MeOf(user);
        var apps = me.Operator ? Apps.All : await lookup.Apps(me.Account, ct);
        var notRunning = knownNames.Except(runningNames).Select(m => new Hidden(m, "Not installed on this host.", "Platform:Modules"));
        var notGiven = runningNames.Where(m => !apps.Allows(m)).Select(m => new Hidden(m, "Not in your apps.", apps.Source));
        var visible = runningNames.Where(apps.Allows);
        return new PlatformView(me, [.. visible], [.. notRunning, .. notGiven], lookup.HasProvider, env.EnvironmentName);
    }

    public async Task<ImmutableHashSet<string>> Modules(ClaimsPrincipal user, CancellationToken ct) =>
        [.. (await For(user, ct)).Modules];

    static Me MeOf(ClaimsPrincipal user) => new(
        user.Identity?.Name ?? "",
        user.HasClaim(PlatformClaims.Operator, "true"),
        user.FindFirstValue(PlatformClaims.Kind) ?? "",
        [.. user.FindAll(ClaimTypes.Role).Select(c => c.Value)]);
}
