using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Platform.Core;

namespace PingPong.Core;

public interface IPingPong
{
    Task<Result<Pong>> Ping(Caller caller, string player, string? message, CancellationToken ct);

    Task<Result<RallyScore>> Rally(Caller caller, string player, int hits, CancellationToken ct);

    Task<Result<Player>> Get(Caller caller, string player, CancellationToken ct);

    Task<Result<Done>> Remove(Caller caller, string player, CancellationToken ct);

    Task<Result<Leaderboard>> Top(Caller caller, int top, CancellationToken ct);

    Task<Result<NodeInfo>> Info(Caller caller, CancellationToken ct);

    Task<Result<Cleared>> ResetAll(Caller caller, CancellationToken ct);
}

public interface IPingPongStore
{
    Task<Player> Hit(string player, string? message, DateTimeOffset now, CancellationToken ct);

    Task<Player?> Find(string player, CancellationToken ct);

    Task Remove(string player, CancellationToken ct);

    Task<ImmutableArray<LeaderboardEntry>> Top(int take, CancellationToken ct);

    Task<ImmutableArray<string>> Players(CancellationToken ct);

    NodeInfo Describe();
}
