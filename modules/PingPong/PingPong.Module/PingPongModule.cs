using System.Collections.Immutable;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PingPong.Core;
using PingPong.Grains;
using PingPong.Mcp;
using Platform.Core;
using Platform.Modules;
using Platform.Orleans;

namespace PingPong.Module;

public sealed class PingPongModule : IModule
{
    public static string Name => Game.Module;

    public static ImmutableArray<ModuleRole> Roles => Game.Roles;

    public static void AddServices(IHostApplicationBuilder builder)
    {
        builder.UsePlatformSilo(StorageNames.PingPong);
        builder.Services.AddSingleton<IPingPongStore, GrainStore>();
        builder.Services.AddSingleton<IPingPong, PingPongOps>();
        builder.Services.AddMcpServer().WithTools<PingPongTools>().WithResources<PingPongSurfaces>();
        builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, PingPongJson.Default));
    }

    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var players = endpoints.MapGroup("/players");
        players.MapPost("/{player}/ping", (string player, string? message, IPingPong ops, HttpContext http, CancellationToken ct) =>
            ops.Ping(http.Caller(), player, message, ct).ToHttp());
        players.MapPost("/{player}/rally", (string player, RallyRequest body, IPingPong ops, HttpContext http, CancellationToken ct) =>
            ops.Rally(http.Caller(), player, body.Hits, ct).ToHttp());
        players.MapGet("/{player}", (string player, IPingPong ops, HttpContext http, CancellationToken ct) =>
            ops.Get(http.Caller(), player, ct).ToHttp());
        players.MapDelete("/{player}", (string player, IPingPong ops, HttpContext http, CancellationToken ct) =>
            ops.Remove(http.Caller(), player, ct).ToHttp());
        players.MapGet("/", (int? top, IPingPong ops, HttpContext http, CancellationToken ct) =>
            ops.Top(http.Caller(), top ?? Game.DefaultTop, ct).ToHttp());
        endpoints.MapGet("/ops/info", (IPingPong ops, HttpContext http, CancellationToken ct) => ops.Info(http.Caller(), ct).ToHttp());
        endpoints.MapPost("/ops/reset-all", (IPingPong ops, HttpContext http, CancellationToken ct) => ops.ResetAll(http.Caller(), ct).ToHttp());
        endpoints.MapGet("/agent/leaderboard", async (IPingPong ops, HttpContext http, CancellationToken ct) =>
            Agent.Payload(PingPongTools.Leaderboard, await ops.Top(http.Caller(), Game.DefaultTop, ct), PingPongJson.Default.Leaderboard));
    }
}
