using Orleans.Runtime;

namespace PingPong.Domain;

/// <summary>Who has pinged the most. A single grain, fine at ping pong scale.</summary>
[Alias("PingPong.ILeaderboardGrain")]
public interface ILeaderboardGrain : IGrainWithIntegerKey
{
    [Alias("Record")]
    Task Record(string player, long count);

    [Alias("Remove")]
    Task Remove(string player);

    [Alias("Top")]
    Task<IReadOnlyList<LeaderboardRow>> Top(int take);

    [Alias("Players")]
    Task<IReadOnlyList<string>> Players();
}

[GenerateSerializer, Immutable, Alias("PingPong.LeaderboardRow")]
public sealed record LeaderboardRow(
    [property: Id(0)] string Player,
    [property: Id(1)] long Count);

[GenerateSerializer, Alias("PingPong.LeaderboardState")]
public sealed class LeaderboardState
{
    [Id(0)] public Dictionary<string, long> Counts { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>Grain type frozen at the name Orleans gave it before this attribute existed, so stored rows still match.</summary>
[GrainType("leaderboard")]
public sealed class LeaderboardGrain(
    [PersistentState("leaderboard", StorageNames.PingPong)] IPersistentState<LeaderboardState> state)
    : Grain, ILeaderboardGrain
{
    public const long Key = 0;

    public async Task Record(string player, long count)
    {
        state.State.Counts[player] = count;
        await state.WriteStateAsync();
    }

    public async Task Remove(string player)
    {
        if (state.State.Counts.Remove(player))
        {
            await state.WriteStateAsync();
        }
    }

    public Task<IReadOnlyList<LeaderboardRow>> Top(int take)
    {
        IReadOnlyList<LeaderboardRow> rows = state.State.Counts
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Take(Math.Clamp(take, 1, 1000))
            .Select(kv => new LeaderboardRow(kv.Key, kv.Value))
            .ToList();
        return Task.FromResult(rows);
    }

    public Task<IReadOnlyList<string>> Players() =>
        Task.FromResult<IReadOnlyList<string>>(state.State.Counts.Keys.Order(StringComparer.Ordinal).ToList());
}
