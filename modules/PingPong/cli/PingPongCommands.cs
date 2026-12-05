using ConsoleAppFramework;
using PingPong.Core;
using Platform.Cli;
using Platform.Core;

namespace PingPong.Cli;

/// <summary>Play ping pong: plat pingpong players ...</summary>
[RegisterCommands("pingpong players")]
public sealed class PingPongPlayerCommands(IPingPong ops, ICallerSource caller)
{
    /// <summary>Send one ping and print the pong.</summary>
    /// <param name="player">Player name: letters, digits, '-', '_' or '.'.</param>
    /// <param name="message">-m, Optional message, echoed back in the pong.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Ping([Argument] string player, string? message = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Ping(caller.Current, player, message, cancellationToken), json, PingPongJson.Default.Pong,
            p => Console.WriteLine(p.Reply + "  (player " + p.Player + ", hit #" + p.Count + ")"));

    /// <summary>Hit the ball many times in a row and report how fast it came back.</summary>
    /// <param name="player">Player name.</param>
    /// <param name="hits">-n, Number of hits, 1 to 1000.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Rally([Argument] string player, int hits = 10, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Rally(caller.Current, player, hits, cancellationToken), json, PingPongJson.Default.RallyScore,
            r => Console.WriteLine("rally of " + r.Hits + " for " + r.Player + ": " + r.ElapsedMilliseconds.ToString("F1") + " ms ("
                + (r.ElapsedMilliseconds / r.Hits).ToString("F2") + " ms/hit), total hits " + r.Count));

    /// <summary>Show one player's totals. Exits 2 if the player has not played.</summary>
    /// <param name="player">Player name.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Get([Argument] string player, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Get(caller.Current, player, cancellationToken), json, PingPongJson.Default.Player,
            p => Output.Fields(("player", p.Name), ("hits", p.Count.ToString()), ("last message", p.LastMessage), ("last ping", Output.When(p.LastPingAt))));

    /// <summary>Show the leaderboard.</summary>
    /// <param name="top">Number of players to show, 1 to 1000.</param>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task<int> List(int top = Game.DefaultTop, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Top(caller.Current, top, cancellationToken), json, PingPongJson.Default.Leaderboard,
            b => Output.Table(["#", "player", "hits"], b.Players.Select(e => (IReadOnlyList<string?>)[e.Rank.ToString(), e.Player, e.Count.ToString()]), "No one has played yet."));

    /// <summary>Remove a player and their hits. Needs pingpong.admin.</summary>
    /// <param name="player">Player name.</param>
    public async Task<int> Remove([Argument] string player, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Remove(caller.Current, player, cancellationToken), false, PlatformJson.Default.Done,
            _ => Console.WriteLine("removed " + player));
}

/// <summary>Operator commands for ping pong: plat pingpong ops ...</summary>
[RegisterCommands("pingpong ops")]
public sealed class PingPongOpsCommands(IPingPong ops, ICallerSource caller)
{
    /// <summary>Show where ping pong runs: binding, storage, cluster and node.</summary>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Info(bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Info(caller.Current, cancellationToken), json, PingPongJson.Default.NodeInfo,
            i => Output.Fields(("binding", i.Binding), ("storage", i.Storage), ("cluster", i.Cluster), ("node", i.Node)));

    /// <summary>Remove every player. Needs pingpong.admin.</summary>
    public async Task<int> ResetAll(CancellationToken cancellationToken = default) =>
        Output.Show(await ops.ResetAll(caller.Current, cancellationToken), false, PingPongJson.Default.Cleared,
            c => Console.WriteLine("removed " + c.Players + " players"));
}
