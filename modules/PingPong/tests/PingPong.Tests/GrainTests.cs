using Orleans.TestingHost;
using PingPong.Grains;

namespace PingPong.Tests;

public sealed class ClusterFixture : IAsyncLifetime
{
    public InProcessTestCluster Cluster { get; } = new InProcessTestClusterBuilder()
        .ConfigureSilo((_, silo) => silo.AddMemoryGrainStorage(StorageNames.PingPong))
        .Build();

    public ValueTask InitializeAsync() => new(Cluster.DeployAsync());

    public ValueTask DisposeAsync() => Cluster.DisposeAsync();
}

[CollectionDefinition(nameof(ClusterCollection))]
public sealed class ClusterCollection : ICollectionFixture<ClusterFixture>;

[Collection(nameof(ClusterCollection))]
public sealed class GrainTests(ClusterFixture fixture)
{
    static readonly DateTimeOffset At = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    IGrainFactory Grains => fixture.Cluster.Client;

    [Fact]
    public async Task Hit_returns_pong_and_counts()
    {
        var player = Grains.GetGrain<IPlayerGrain>("grain-count");
        var first = await player.Hit(null, At);
        var second = await player.Hit("hello", At.AddSeconds(1));

        Assert.Equal(("pong", 1L), (first.Reply, first.Count));
        Assert.Equal(("pong: hello", 2L, At.AddSeconds(1)), (second.Reply, second.Count, second.At));
        var snapshot = await player.GetSnapshot();
        Assert.Equal((2L, "hello"), (snapshot.Count, snapshot.LastMessage));
    }

    [Fact]
    public async Task Reset_clears_the_player_and_the_board()
    {
        var player = Grains.GetGrain<IPlayerGrain>("grain-reset");
        await player.Hit(null, At);
        await player.Reset();

        Assert.Equal(0, (await player.GetSnapshot()).Count);
        Assert.DoesNotContain("grain-reset", await Grains.GetGrain<ILeaderboardGrain>(LeaderboardGrain.Key).Players());
    }

    [Fact]
    public async Task Board_orders_by_hits_then_name()
    {
        for (var i = 0; i < 3; i++)
        {
            await Grains.GetGrain<IPlayerGrain>("lb-zed").Hit(null, At);
        }

        await Grains.GetGrain<IPlayerGrain>("lb-amy").Hit(null, At);
        await Grains.GetGrain<IPlayerGrain>("lb-bea").Hit(null, At);

        var top = await Grains.GetGrain<ILeaderboardGrain>(LeaderboardGrain.Key).Top(1000);
        var mine = top.Where(r => r.Player.StartsWith("lb-", StringComparison.Ordinal)).ToList();
        Assert.Equal(["lb-zed", "lb-amy", "lb-bea"], mine.Select(r => r.Player));
    }

    [Fact]
    public async Task State_survives_deactivation()
    {
        var player = Grains.GetGrain<IPlayerGrain>("grain-durable");
        await player.Hit("kept", At);
        await Grains.GetGrain<IManagementGrain>(0).ForceActivationCollection(TimeSpan.Zero, TestContext.Current.CancellationToken);

        var snapshot = await player.GetSnapshot();
        Assert.Equal((1L, "kept"), (snapshot.Count, snapshot.LastMessage));
    }
}
