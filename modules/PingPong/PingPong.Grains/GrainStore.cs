using System.Collections.Immutable;
using PingPong.Core;
using Platform.Orleans;

namespace PingPong.Grains;

public sealed class GrainStore(IGrainFactory grains, HostingMode mode, ILocalSiloDetails silo) : IPingPongStore
{
    public async Task<Player> Hit(string player, string? message, DateTimeOffset now, CancellationToken ct)
    {
        var pong = await grains.GetGrain<IPlayerGrain>(player).Hit(message, now);
        return new Player(player, pong.Count, message, pong.At);
    }

    public async Task<Player?> Find(string player, CancellationToken ct)
    {
        var snapshot = await grains.GetGrain<IPlayerGrain>(player).GetSnapshot();
        return new Player(player, snapshot.Count, snapshot.LastMessage, snapshot.LastPingAt);
    }

    public Task Remove(string player, CancellationToken ct) => grains.GetGrain<IPlayerGrain>(player).Reset();

    public async Task<ImmutableArray<LeaderboardEntry>> Top(int take, CancellationToken ct) =>
        [.. (await Leaderboard.Top(take)).Select((r, i) => new LeaderboardEntry(i + 1, r.Player, r.Count))];

    public async Task<ImmutableArray<string>> Players(CancellationToken ct) => [.. await Leaderboard.Players()];

    public NodeInfo Describe() => new("host", mode.Storage, mode.ClusterId + "/" + mode.ServiceId, silo.SiloAddress.ToString());

    ILeaderboardGrain Leaderboard => grains.GetGrain<ILeaderboardGrain>(LeaderboardGrain.Key);
}
