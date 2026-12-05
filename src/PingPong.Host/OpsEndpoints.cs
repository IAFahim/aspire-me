using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using PingPong.Contracts;
using PingPong.Domain;

namespace PingPong.Host;

/// <summary>Admin endpoints for the CLI's <c>ops</c> commands. Every call needs the admin key header.</summary>
public static class OpsEndpoints
{
    public const string AdminKeyConfig = "PingPong:AdminKey";

    public static IEndpointRouteBuilder MapOpsEndpoints(this IEndpointRouteBuilder app)
    {
        var ops = app.MapGroup("/ops").WithTags("ops").AddEndpointFilter(RequireAdminKey);

        ops.MapGet("/info", (IHostEnvironment env, HostingMode mode, ILocalSiloDetails silo) =>
            TypedResults.Ok(new ServerInfoResponse(
                env.EnvironmentName,
                mode.Clustering,
                mode.Storage,
                mode.ClusterId,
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

    private static async ValueTask<object?> RequireAdminKey(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var expected = http.RequestServices.GetRequiredService<IConfiguration>()[AdminKeyConfig];
        if (string.IsNullOrEmpty(expected))
        {
            return TypedResults.Problem(
                $"Admin endpoints are off: {AdminKeyConfig} is not configured.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        var given = http.Request.Headers[Routes.AdminKeyHeader].ToString();
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(expected)))
        {
            return TypedResults.Problem("Missing or wrong admin key.", statusCode: StatusCodes.Status401Unauthorized);
        }

        return await next(context);
    }
}
