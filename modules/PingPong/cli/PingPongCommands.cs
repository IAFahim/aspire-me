using ConsoleAppFramework;
using PingPong.Contracts;
using Platform.Cli;

namespace PingPong.Cli;

/// <summary>Play ping pong against the server: <c>plat pingpong players ...</c>.</summary>
[RegisterCommands("pingpong players")]
public sealed class PingPongPlayerCommands(PlatApi api)
{
    /// <summary>Send one ping and print the pong.</summary>
    /// <param name="player">Player name: letters, digits, '-', '_' or '.'.</param>
    /// <param name="message">-m, Optional message, echoed back in the pong.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task Ping([Argument] string player, string? message = null, bool json = false, CancellationToken cancellationToken = default)
    {
        var pong = await api.PostAsync(Routes.Ping(player), new PingRequest(message),
            ContractsJson.Default.PingRequest, ContractsJson.Default.PongResponse, cancellationToken);
        if (json)
        {
            Output.Json(pong, ContractsJson.Default.PongResponse);
            return;
        }

        Console.WriteLine($"{pong.Reply}  (player {pong.Player}, hit #{pong.Count})");
    }

    /// <summary>Hit the ball many times in a row and report how fast the server returned it.</summary>
    /// <param name="player">Player name.</param>
    /// <param name="hits">-n, Number of hits, 1 to 1000.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task Rally([Argument] string player, int hits = 10, bool json = false, CancellationToken cancellationToken = default)
    {
        var rally = await api.PostAsync(Routes.Rally(player), new RallyRequest(hits),
            ContractsJson.Default.RallyRequest, ContractsJson.Default.RallyResponse, cancellationToken);
        if (json)
        {
            Output.Json(rally, ContractsJson.Default.RallyResponse);
            return;
        }

        var perHit = rally.ElapsedMilliseconds / rally.Hits;
        Console.WriteLine($"rally of {rally.Hits} for {rally.Player}: {rally.ElapsedMilliseconds:F1} ms ({perHit:F2} ms/hit), total hits {rally.Count}");
    }

    /// <summary>Show one player's totals. Exits 2 if the player has not played.</summary>
    /// <param name="player">Player name.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Get([Argument] string player, bool json = false, CancellationToken cancellationToken = default)
    {
        var stats = await api.FindAsync(Routes.Player(player), ContractsJson.Default.PlayerResponse, cancellationToken);
        if (stats is null)
        {
            ConsoleApp.LogError($"{player} has not played yet.");
            return 2;
        }

        if (json)
        {
            Output.Json(stats, ContractsJson.Default.PlayerResponse);
            return 0;
        }

        Output.Fields(("player", stats.Player), ("hits", stats.Count.ToString()),
            ("last hit", Output.When(stats.LastPingAt)), ("last message", stats.LastMessage));
        return 0;
    }

    /// <summary>Show the leaderboard.</summary>
    /// <param name="top">Number of players to show.</param>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task List(int top = 10, bool json = false, CancellationToken cancellationToken = default)
    {
        var board = await api.GetAsync($"{Routes.Players}?top={top}", ContractsJson.Default.LeaderboardResponse, cancellationToken);
        if (json)
        {
            Output.Json(board, ContractsJson.Default.LeaderboardResponse);
            return;
        }

        Output.Table(["#", "PLAYER", "HITS"],
            board.Players.Select(p => (IReadOnlyList<string?>)[p.Rank.ToString(), p.Player, p.Count.ToString()]),
            "No one has played yet.");
    }

    /// <summary>Reset one player's hits to zero.</summary>
    /// <param name="player">Player name.</param>
    public async Task Remove([Argument] string player, CancellationToken cancellationToken = default)
    {
        await api.SendAsync(HttpMethod.Delete, Routes.Player(player), cancellationToken);
        Console.WriteLine($"{player} reset.");
    }
}

/// <summary>Operator commands for ping pong: <c>plat pingpong ops ...</c>.</summary>
[RegisterCommands("pingpong ops")]
public sealed class PingPongOpsCommands(PlatApi api)
{
    /// <summary>Show how the host is wired: environment, clustering, storage and silo.</summary>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task Info(bool json = false, CancellationToken cancellationToken = default)
    {
        var info = await api.GetAsync(Routes.OpsInfo, ContractsJson.Default.ServerInfoResponse, cancellationToken);
        if (json)
        {
            Output.Json(info, ContractsJson.Default.ServerInfoResponse);
            return;
        }

        Output.Fields(("environment", info.Environment), ("clustering", info.Clustering), ("storage", info.Storage),
            ("cluster id", info.ClusterId), ("service id", info.ServiceId), ("silo", info.Silo), ("version", info.Version));
    }

    /// <summary>Reset every player on the leaderboard.</summary>
    public async Task ResetAll(CancellationToken cancellationToken = default)
    {
        var result = await api.PostAsync(Routes.OpsResetAll, ContractsJson.Default.ResetAllResponse, cancellationToken);
        Console.WriteLine($"reset {result.PlayersReset} players.");
    }
}
