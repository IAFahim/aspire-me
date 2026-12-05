using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using PingPong.Contracts;
using PingPong.Domain;
using Platform.Orleans;

namespace PingPong.Module;

/// <summary>Operator endpoints behind <c>plat pingpong ops</c>. The host's sign-in already guards everything under /api.</summary>
internal static class OpsEndpoints
{
    public static IEndpointRouteBuilder MapOpsEndpoints(this IEndpointRouteBuilder app)
    {
        var ops = app.MapGroup("/ops");

        ops.MapGet("/info", (IHostEnvironment env, HostingMode mode, ILocalSiloDetails silo) =>
            TypedResults.Ok(new ServerInfoResponse(
                env.EnvironmentName,
                mode.Clustering,
                mode.Storage,
                mode.ClusterId,
                mode.ServiceId,
                silo.SiloAddress.ToString(),
                typeof(OpsEndpoints).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown")));

        ops.MapPost("/reset-all", async (IGrainFactory grains) =>
        {
            var leaderboard = grains.GetGrain<ILeaderboardGrain>(LeaderboardGrain.Key);
            var players = await leaderboard.Players();
            foreach (var player in players)
            {
                await grains.GetGrain<IPlayerGrain>(player).Reset();
            }

            return TypedResults.Ok(new ResetAllResponse(players.Count));
        });

        return app;
    }
}
