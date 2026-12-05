using ConsoleAppFramework;
using PingPong.Cli.Api;

namespace PingPong.Cli.Commands.Players;

/// <summary>Play ping pong against the server.</summary>
public sealed class PlayerCommands(PingPongApiClient api)
{
    /// <summary>Send one ping and print the pong.</summary>
    /// <param name="player">Player name: letters, digits, '-', '_' or '.'.</param>
    /// <param name="message">-m, Optional message, echoed back in the pong.</param>
    public async Task Ping([Argument] string player, string? message = null, CancellationToken cancellationToken = default)
    {
        var pong = await api.PingAsync(player, message, cancellationToken);
        Console.WriteLine($"{pong.Reply}  (player {pong.Player}, hit #{pong.Count})");
    }

    /// <summary>Hit the ball many times in a row and report how fast the server returned it.</summary>
    /// <param name="player">Player name.</param>
    /// <param name="hits">-n, Number of hits, 1 to 1000.</param>
    public async Task Rally([Argument] string player, int hits = 10, CancellationToken cancellationToken = default)
    {
        var rally = await api.RallyAsync(player, hits, cancellationToken);
        var perHit = rally.ElapsedMilliseconds / rally.Hits;
        Console.WriteLine($"rally of {rally.Hits} for {rally.Player}: {rally.ElapsedMilliseconds:F1} ms ({perHit:F2} ms/hit), total hits {rally.Count}");
    }

    /// <summary>Show one player's totals.</summary>
    /// <param name="player">Player name.</param>
    public async Task<int> Get([Argument] string player, CancellationToken cancellationToken = default)
    {
        var stats = await api.GetPlayerAsync(player, cancellationToken);
        if (stats is null)
        {
            ConsoleApp.LogError($"{player} has not played yet.");
            return 2;
        }

        Console.WriteLine($"{stats.Player}: {stats.Count} hits, last at {stats.LastPingAt:u}" +
                          (stats.LastMessage is null ? "" : $", last message \"{stats.LastMessage}\""));
        return 0;
    }

    /// <summary>Show the leaderboard.</summary>
    /// <param name="top">Number of players to show.</param>
    public async Task List(int top = 10, CancellationToken cancellationToken = default)
    {
        var board = await api.LeaderboardAsync(top, cancellationToken);
        if (board.Players.Count == 0)
        {
            Console.WriteLine("No one has played yet.");
            return;
        }

        var width = Math.Max(6, board.Players.Max(p => p.Player.Length));
        Console.WriteLine($"{"#",3}  {"PLAYER".PadRight(width)}  HITS");
        foreach (var entry in board.Players)
        {
            Console.WriteLine($"{entry.Rank,3}  {entry.Player.PadRight(width)}  {entry.Count}");
        }
    }

    /// <summary>Reset one player's hits to zero.</summary>
    /// <param name="player">Player name.</param>
    public async Task Remove([Argument] string player, CancellationToken cancellationToken = default)
    {
        await api.ResetPlayerAsync(player, cancellationToken);
        Console.WriteLine($"{player} reset.");
    }
}
