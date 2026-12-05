using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;
using PingPong.Core;
using PingPong.Mcp;
using Platform.Cli;
using Platform.Core;

namespace PingPong.Cli;

public sealed class PingPongCli : ICliModule
{
    public static void Bind(CliServices services) =>
        services.Add<IPingPong>(s => s.Settings.IsLocal
            ? new PingPongOps(new MemoryStore(), s.Get<IClock>(), s.Get<IChanges>())
            : new PingPongHttp(s.Get<PlatHttp>()));

    public static void Tools(IMcpServerBuilder mcp, CliServices cli)
    {
        mcp.Services.AddSingleton(cli.Get<IPingPong>());
        mcp.WithTools<PingPongTools>().WithResources<PingPongSurfaces>();
    }
}

public sealed class PingPongHttp(PlatHttp http) : IPingPong
{
    const string Players = "/api/pingpong/players/";

    public Task<Result<Pong>> Ping(Caller caller, string player, string? message, CancellationToken ct) =>
        http.Post(Players + PlatHttp.Segment(player) + "/ping" + PlatHttp.Query("message", message), PingPongJson.Default.Pong, ct);

    public Task<Result<RallyScore>> Rally(Caller caller, string player, int hits, CancellationToken ct) =>
        http.Post(Players + PlatHttp.Segment(player) + "/rally", new RallyRequest(hits), PingPongJson.Default.RallyRequest, PingPongJson.Default.RallyScore, ct);

    public Task<Result<Player>> Get(Caller caller, string player, CancellationToken ct) =>
        http.Get(Players + PlatHttp.Segment(player), PingPongJson.Default.Player, ct);

    public Task<Result<Done>> Remove(Caller caller, string player, CancellationToken ct) =>
        http.Delete(Players + PlatHttp.Segment(player), ct);

    public Task<Result<Leaderboard>> Top(Caller caller, int top, CancellationToken ct) =>
        http.Get(Players + "?top=" + top, PingPongJson.Default.Leaderboard, ct);

    public Task<Result<NodeInfo>> Info(Caller caller, CancellationToken ct) =>
        http.Get("/api/pingpong/ops/info", PingPongJson.Default.NodeInfo, ct);

    public Task<Result<Cleared>> ResetAll(Caller caller, CancellationToken ct) =>
        http.Post("/api/pingpong/ops/reset-all", PingPongJson.Default.Cleared, ct);
}
