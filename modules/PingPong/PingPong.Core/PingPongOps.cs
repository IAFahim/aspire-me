using System.Threading;
using System.Threading.Tasks;
using Platform.Core;

namespace PingPong.Core;

public sealed class PingPongOps(IPingPongStore store, IClock clock, IChanges changes) : IPingPong
{
    public async Task<Result<Pong>> Ping(Caller caller, string player, string? message, CancellationToken ct)
    {
        var errors = Rules.Ping(player, message);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        var hit = await store.Hit(player, Game.Normalize(message), clock.Now, ct);
        changes.Changed(Game.Module, "players", player);
        return Game.PongOf(hit);
    }

    public async Task<Result<RallyScore>> Rally(Caller caller, string player, int hits, CancellationToken ct)
    {
        var errors = Rules.Rally(player, hits);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        var start = clock.Now;
        var last = await Play(player, hits, ct);
        changes.Changed(Game.Module, "rally", player);
        return new RallyScore(player, hits, last.Count, (clock.Now - start).TotalMilliseconds);
    }

    public async Task<Result<Player>> Get(Caller caller, string player, CancellationToken ct)
    {
        var errors = Rules.Ping(player, null);
        return errors.IsEmpty ? Found(await store.Find(player, ct), player) : errors;
    }

    public async Task<Result<Done>> Remove(Caller caller, string player, CancellationToken ct)
    {
        var errors = Rules.Remove(caller, player);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        await store.Remove(player, ct);
        changes.Changed(Game.Module, "players", player);
        return new Done();
    }

    public async Task<Result<Leaderboard>> Top(Caller caller, int top, CancellationToken ct) =>
        Rules.Top(top) is { } error ? error : new Leaderboard(await store.Top(top, ct));

    public Task<Result<NodeInfo>> Info(Caller caller, CancellationToken ct) =>
        Task.FromResult<Result<NodeInfo>>(store.Describe());

    public async Task<Result<Cleared>> ResetAll(Caller caller, CancellationToken ct)
    {
        if (Rules.Admin(caller) is { } error)
        {
            return error;
        }

        var players = await store.Players(ct);
        foreach (var player in players)
        {
            await store.Remove(player, ct);
        }

        changes.Changed(Game.Module, "players", "*");
        return new Cleared(players.Length);
    }

    async Task<Player> Play(string player, int hits, CancellationToken ct)
    {
        var last = Game.Empty(player);
        for (var hit = 1; hit <= hits; hit++)
        {
            last = await store.Hit(player, Game.RallyMessage(hit, hits), clock.Now, ct);
        }

        return last;
    }

    static Result<Player> Found(Player? player, string name) =>
        player is { Count: > 0 } ? player : Errors.NotFound("player", "No player named " + name + ".");
}
