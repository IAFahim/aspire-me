using System.Collections.Immutable;
using Microsoft.Extensions.Caching.Hybrid;
using Platform.Modules;

namespace Platform.Host;

internal sealed class Lookup(HybridCache cache, IServiceProvider services)
{
    static readonly HybridCacheEntryOptions Entry = new() { Expiration = TimeSpan.FromSeconds(30), LocalCacheExpiration = TimeSpan.FromSeconds(30) };

    IIdentityProvider? Provider => services.GetService<IIdentityProvider>();

    public bool HasProvider => Provider is not null;

    public async Task<ImmutableArray<string>> Roles(string account, CancellationToken ct) =>
        Provider is { } provider
            ? (await cache.GetOrCreateAsync("roles:" + account, async c => new RoleSet(await provider.Roles(account, c)), Entry, [IdentityCache.Tag], ct)).Names
            : [];

    public async Task<Apps> Apps(string account, CancellationToken ct) =>
        Provider is { } provider
            ? await cache.GetOrCreateAsync("apps:" + account, c => new ValueTask<Apps>(provider.Apps(account, c)), Entry, [IdentityCache.Tag], ct)
            : Platform.Modules.Apps.All;
}
