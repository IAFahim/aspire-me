using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PingPong.Core;

namespace PingPong.Cli;

public sealed class MemoryStore : IPingPongStore
{
    readonly Lock gate = new();
    ImmutableDictionary<string, Player> players = ImmutableDictionary.Create<string, Player>(StringComparer.Ordinal);

    public Task<Player> Hit(string player, string? message, DateTimeOffset now, CancellationToken ct)
    {
        lock (gate)
        {
            var next = Game.Hit(players.GetValueOrDefault(player) ?? Game.Empty(player), message, now);
            players = players.SetItem(player, next);
            return Task.FromResult(next);
        }
    }

    public Task<Player?> Find(string player, CancellationToken ct) => Task.FromResult(players.GetValueOrDefault(player));

    public Task Remove(string player, CancellationToken ct)
    {
        lock (gate)
        {
            players = players.Remove(player);
        }

        return Task.CompletedTask;
    }

    public Task<ImmutableArray<LeaderboardEntry>> Top(int take, CancellationToken ct) =>
        Task.FromResult(Game.Top(players.Select(p => new System.Collections.Generic.KeyValuePair<string, long>(p.Key, p.Value.Count)), take));

    public Task<ImmutableArray<string>> Players(CancellationToken ct) => Task.FromResult(players.Keys.Order(StringComparer.Ordinal).ToImmutableArray());

    public NodeInfo Describe() => new("local", "memory", "none", "plat");
}
