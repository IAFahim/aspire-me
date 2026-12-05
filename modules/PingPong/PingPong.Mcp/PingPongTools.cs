using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PingPong.Core;
using Platform.Core;
using Platform.Mcp;

namespace PingPong.Mcp;

[McpServerToolType]
public sealed class PingPongTools(IPingPong ops, ICallerSource caller)
{
    public static readonly Surface Leaderboard = new(Game.Module, "leaderboard", Templates.Read(typeof(PingPongTools).Assembly, "leaderboard.a2ui.json"));

    [McpServerTool(Name = "pingpong_ping", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Hit the ball once for a player. Returns the reply and the player's new count.")]
    public Task<CallToolResult> Ping(
        [Description("Player name: 1 to 64 letters, digits, '-', '_' or '.'.")] string player,
        [Description("Optional message, at most 200 characters.")] string? message = null,
        CancellationToken ct = default) =>
        ops.Ping(caller.Current, player, message, ct).ToTool(PingPongJson.Default.Pong);

    [McpServerTool(Name = "pingpong_rally", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Hit the ball many times in a row for a player.")]
    public Task<CallToolResult> Rally(
        [Description("Player name.")] string player,
        [Description("Number of hits, 1 to 1000.")] int hits,
        CancellationToken ct = default) =>
        ops.Rally(caller.Current, player, hits, ct).ToTool(PingPongJson.Default.RallyScore);

    [McpServerTool(Name = "pingpong_player", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Read one player's count and last message.")]
    public Task<CallToolResult> Player([Description("Player name.")] string player, CancellationToken ct = default) =>
        ops.Get(caller.Current, player, ct).ToTool(PingPongJson.Default.Player);

    [McpServerTool(Name = "pingpong_leaderboard", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The players with the most hits, best first. Also renders as the A2UI surface a2ui://pingpong/leaderboard.")]
    public Task<CallToolResult> Top([Description("How many players, 1 to 1000.")] int top = Game.DefaultTop, CancellationToken ct = default) =>
        ops.Top(caller.Current, top, ct).ToSurface(PingPongJson.Default.Leaderboard, Leaderboard);

    [McpServerTool(Name = "pingpong_remove", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [McpMeta("role", Game.Admin)]
    [Description("Remove a player and their count. Needs the role pingpong.admin.")]
    public Task<CallToolResult> Remove([Description("Player name.")] string player, CancellationToken ct = default) =>
        ops.Remove(caller.Current, player, ct).ToTool(PlatformJson.Default.Done);
}

[McpServerResourceType]
public sealed class PingPongSurfaces
{
    [McpServerResource(UriTemplate = "a2ui://pingpong/leaderboard", Name = "pingpong_leaderboard_surface", MimeType = Surface.MimeType)]
    [Description("A2UI v1.0 template for the leaderboard. Data comes from the pingpong_leaderboard tool.")]
    public static ResourceContents Leaderboard() => PingPongTools.Leaderboard.Contents();
}
