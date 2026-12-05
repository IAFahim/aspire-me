using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using PingPong.Contracts;
using PingPong.Domain;

namespace PingPong.Module;

/// <summary>Public ping pong API. Maps HTTP DTOs (Contracts) to grain calls (Domain) and back.</summary>
internal static class PlayerEndpoints
{
    public const int MaxPlayerNameLength = 64;
    public const int MaxRallyHits = 1000;

    public static IEndpointRouteBuilder MapPlayerEndpoints(this IEndpointRouteBuilder app)
    {
        var players = app.MapGroup("/players");

        players.MapPost("/{player}/ping", Ping);
        players.MapPost("/{player}/rally", Rally);
        players.MapGet("/{player}", GetPlayer);
        players.MapDelete("/{player}", ResetPlayer);
        players.MapGet("/", Leaderboard);

        return app;
    }

    private static async Task<Results<Ok<PongResponse>, ValidationProblem>> Ping(
        string player, PingRequest? request, IGrainFactory grains)
    {
        if (Validate(player, request?.Message) is { } problem)
        {
            return problem;
        }

        var pong = await grains.GetGrain<IPlayerGrain>(player).Ping(request?.Message);
        return TypedResults.Ok(new PongResponse(player, pong.Reply, pong.Count, pong.At));
    }

    private static async Task<Results<Ok<RallyResponse>, ValidationProblem>> Rally(
        string player, RallyRequest request, IGrainFactory grains)
    {
        if (Validate(player, null) is { } problem)
        {
            return problem;
        }

        if (request.Hits is < 1 or > MaxRallyHits)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(RallyRequest.Hits)] = [$"Hits must be between 1 and {MaxRallyHits}."],
            });
        }

        var grain = grains.GetGrain<IPlayerGrain>(player);
        var stopwatch = Stopwatch.StartNew();
        Pong last = default!;
        for (var i = 0; i < request.Hits; i++)
        {
            last = await grain.Ping($"rally {i + 1}/{request.Hits}");
        }

        return TypedResults.Ok(new RallyResponse(player, request.Hits, last.Count, stopwatch.Elapsed.TotalMilliseconds));
    }

    private static async Task<Results<Ok<PlayerResponse>, NotFound, ValidationProblem>> GetPlayer(
        string player, IGrainFactory grains)
    {
        if (Validate(player, null) is { } problem)
        {
            return problem;
        }

        var snapshot = await grains.GetGrain<IPlayerGrain>(player).GetSnapshot();
        if (snapshot.Count == 0)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(new PlayerResponse(player, snapshot.Count, snapshot.LastMessage, snapshot.LastPingAt));
    }

    private static async Task<Results<NoContent, ValidationProblem>> ResetPlayer(string player, IGrainFactory grains)
    {
        if (Validate(player, null) is { } problem)
        {
            return problem;
        }

        await grains.GetGrain<IPlayerGrain>(player).Reset();
        return TypedResults.NoContent();
    }

    private static async Task<Ok<LeaderboardResponse>> Leaderboard(IGrainFactory grains, int? top)
    {
        var rows = await grains.GetGrain<ILeaderboardGrain>(LeaderboardGrain.Key).Top(top ?? 10);
        var entries = rows.Select((r, i) => new LeaderboardEntry(i + 1, r.Player, r.Count)).ToList();
        return TypedResults.Ok(new LeaderboardResponse(entries));
    }

    private static ValidationProblem? Validate(string player, string? message)
    {
        var errors = new Dictionary<string, string[]>();
        if (player.Length is 0 or > MaxPlayerNameLength || !player.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))
        {
            errors["player"] = [$"Player names are 1-{MaxPlayerNameLength} characters: letters, digits, '-', '_' or '.'."];
        }

        if (message is { Length: > PlayerGrain.MaxMessageLength })
        {
            errors[nameof(PingRequest.Message)] = [$"Message is longer than {PlayerGrain.MaxMessageLength} characters."];
        }

        return errors.Count == 0 ? null : TypedResults.ValidationProblem(errors);
    }
}
