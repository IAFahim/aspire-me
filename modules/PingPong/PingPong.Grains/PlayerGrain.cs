using Orleans.Runtime;
using PingPong.Core;

namespace PingPong.Grains;

[Alias("PingPong.IPlayerGrain")]
public interface IPlayerGrain : IGrainWithStringKey
{
    [Alias("Hit")]
    Task<Pong> Hit(string? message, DateTimeOffset now);

    [Alias("GetSnapshot")]
    Task<PlayerSnapshot> GetSnapshot();

    [Alias("Reset")]
    Task Reset();
}

[GenerateSerializer, Immutable, Alias("PingPong.Pong")]
public sealed record Pong(
    [property: Id(0)] string Reply,
    [property: Id(1)] long Count,
    [property: Id(2)] DateTimeOffset At);

[GenerateSerializer, Immutable, Alias("PingPong.PlayerSnapshot")]
public sealed record PlayerSnapshot(
    [property: Id(0)] long Count,
    [property: Id(1)] string? LastMessage,
    [property: Id(2)] DateTimeOffset? LastPingAt);

[GenerateSerializer, Alias("PingPong.PlayerState")]
public sealed class PlayerState
{
    [Id(0)] public long Count { get; set; }
    [Id(1)] public string? LastMessage { get; set; }
    [Id(2)] public DateTimeOffset? LastPingAt { get; set; }
}

[GrainType("player")]
public sealed class PlayerGrain(
    [PersistentState("player", StorageNames.PingPong)] IPersistentState<PlayerState> state) : Grain, IPlayerGrain
{
    public async Task<Pong> Hit(string? message, DateTimeOffset now)
    {
        var next = Game.Hit(Read(), message, now);
        Write(next);
        await state.WriteStateAsync();
        await GrainFactory.GetGrain<ILeaderboardGrain>(LeaderboardGrain.Key).Record(next.Name, next.Count);
        return new Pong(Game.Reply(next.LastMessage), next.Count, next.LastPingAt!.Value);
    }

    public Task<PlayerSnapshot> GetSnapshot() =>
        Task.FromResult(new PlayerSnapshot(state.State.Count, state.State.LastMessage, state.State.LastPingAt));

    public async Task Reset()
    {
        await state.ClearStateAsync();
        state.State = new PlayerState();
        await GrainFactory.GetGrain<ILeaderboardGrain>(LeaderboardGrain.Key).Remove(this.GetPrimaryKeyString());
    }

    Player Read() => new(this.GetPrimaryKeyString(), state.State.Count, state.State.LastMessage, state.State.LastPingAt);

    void Write(Player player)
    {
        state.State.Count = player.Count;
        state.State.LastMessage = player.LastMessage;
        state.State.LastPingAt = player.LastPingAt;
    }
}
