using Orleans.Runtime;

namespace PingPong.Domain;

/// <summary>One player at the table. Keyed by player name.</summary>
[Alias("PingPong.IPlayerGrain")]
public interface IPlayerGrain : IGrainWithStringKey
{
    [Alias("Ping")]
    Task<Pong> Ping(string? message);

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

/// <summary>
/// Stored grain state. Never uses Contracts types, and every field keeps a stable [Id]
/// so renaming a property does not break stored data.
/// </summary>
[GenerateSerializer, Alias("PingPong.PlayerState")]
public sealed class PlayerState
{
    [Id(0)] public long Count { get; set; }
    [Id(1)] public string? LastMessage { get; set; }
    [Id(2)] public DateTimeOffset? LastPingAt { get; set; }
}

/// <summary>Grain type frozen at the name Orleans gave it before this attribute existed, so stored rows still match.</summary>
[GrainType("player")]
public sealed class PlayerGrain(
    [PersistentState("player", StorageNames.PingPong)] IPersistentState<PlayerState> state,
    TimeProvider time) : Grain, IPlayerGrain
{
    public const int MaxMessageLength = 200;

    public async Task<Pong> Ping(string? message)
    {
        message = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
        if (message is { Length: > MaxMessageLength })
        {
            throw new ArgumentException($"Message is longer than {MaxMessageLength} characters.", nameof(message));
        }

        var now = time.GetUtcNow();
        state.State.Count++;
        state.State.LastMessage = message;
        state.State.LastPingAt = now;
        await state.WriteStateAsync();

        await GrainFactory.GetGrain<ILeaderboardGrain>(LeaderboardGrain.Key)
            .Record(this.GetPrimaryKeyString(), state.State.Count);

        return new Pong(message is null ? "pong" : $"pong: {message}", state.State.Count, now);
    }

    public Task<PlayerSnapshot> GetSnapshot() =>
        Task.FromResult(new PlayerSnapshot(state.State.Count, state.State.LastMessage, state.State.LastPingAt));

    public async Task Reset()
    {
        await state.ClearStateAsync();
        state.State = new PlayerState();
        await GrainFactory.GetGrain<ILeaderboardGrain>(LeaderboardGrain.Key).Remove(this.GetPrimaryKeyString());
    }
}
