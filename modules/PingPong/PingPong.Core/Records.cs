using System;
using System.Collections.Immutable;

namespace PingPong.Core;

public sealed record Player(string Name, long Count, string? LastMessage, DateTimeOffset? LastPingAt);

public sealed record Pong(string Player, string Reply, long Count, DateTimeOffset At);

public sealed record RallyScore(string Player, int Hits, long Count, double ElapsedMilliseconds);

public sealed record LeaderboardEntry(int Rank, string Player, long Count);

public sealed record Leaderboard(ImmutableArray<LeaderboardEntry> Players);

public sealed record NodeInfo(string Binding, string Storage, string Cluster, string Node);

public sealed record Cleared(int Players);

public sealed record RallyRequest(int Hits);
