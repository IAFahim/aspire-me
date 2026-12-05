namespace PingPong.Contracts;

/// <summary>Body of <c>POST /api/pingpong/players/{player}/ping</c>. The message is optional.</summary>
public sealed record PingRequest(string? Message = null);

/// <summary>The server's answer to one ping.</summary>
public sealed record PongResponse(string Player, string Reply, long Count, DateTimeOffset At);

/// <summary>Body of <c>POST /api/pingpong/players/{player}/rally</c>: hit the ball this many times in a row.</summary>
public sealed record RallyRequest(int Hits);

public sealed record RallyResponse(string Player, int Hits, long Count, double ElapsedMilliseconds);

/// <summary>One player's totals.</summary>
public sealed record PlayerResponse(string Player, long Count, string? LastMessage, DateTimeOffset? LastPingAt);

/// <summary>Players ordered by ping count, highest first.</summary>
public sealed record LeaderboardResponse(IReadOnlyList<LeaderboardEntry> Players);

public sealed record LeaderboardEntry(int Rank, string Player, long Count);

/// <summary>What the running host is configured with.</summary>
public sealed record ServerInfoResponse(
    string Environment,
    string Clustering,
    string Storage,
    string ClusterId,
    string ServiceId,
    string Silo,
    string Version);

public sealed record ResetAllResponse(int PlayersReset);
