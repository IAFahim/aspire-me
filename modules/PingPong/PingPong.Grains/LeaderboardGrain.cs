using Orleans.Runtime;
using PingPong.Core;

namespace PingPong.Grains;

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

    public Task<IReadOnlyList<LeaderboardRow>> Top(int take) =>
        Task.FromResult<IReadOnlyList<LeaderboardRow>>(
            [.. Game.Top(state.State.Counts, take).Select(e => new LeaderboardRow(e.Player, e.Count))]);

    public Task<IReadOnlyList<string>> Players() =>
        Task.FromResult<IReadOnlyList<string>>([.. state.State.Counts.Keys.Order(StringComparer.Ordinal)]);
}
