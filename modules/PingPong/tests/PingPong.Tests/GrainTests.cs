using Orleans.TestingHost;
using PingPong.Domain;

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
    private IGrainFactory Grains => fixture.Cluster.Client;

    [Fact]
    public async Task Ping_returns_pong_and_counts_hits()
    {
        var player = Grains.GetGrain<IPlayerGrain>("grain-count");

        var first = await player.Ping(null);
        var second = await player.Ping("  hello  ");

        Assert.Equal("pong", first.Reply);
        Assert.Equal(1, first.Count);
        Assert.Equal("pong: hello", second.Reply);
        Assert.Equal(2, second.Count);

        var snapshot = await player.GetSnapshot();
        Assert.Equal(2, snapshot.Count);
        Assert.Equal("hello", snapshot.LastMessage);
        Assert.NotNull(snapshot.LastPingAt);
    }

    [Fact]
    public async Task Ping_rejects_overlong_message()
    {
        var player = Grains.GetGrain<IPlayerGrain>("grain-long");
        await Assert.ThrowsAsync<ArgumentException>(() => player.Ping(new string('x', PlayerGrain.MaxMessageLength + 1)));
        Assert.Equal(0, (await player.GetSnapshot()).Count);
    }

    [Fact]
    public async Task Reset_clears_player_and_removes_from_leaderboard()
    {
        var player = Grains.GetGrain<IPlayerGrain>("grain-reset");
        await player.Ping(null);

        await player.Reset();

        Assert.Equal(0, (await player.GetSnapshot()).Count);
        var players = await Grains.GetGrain<ILeaderboardGrain>(LeaderboardGrain.Key).Players();
        Assert.DoesNotContain("grain-reset", players);
    }

    [Fact]
    public async Task Leaderboard_orders_by_hits_then_name()
    {
        for (var i = 0; i < 3; i++)
        {
            await Grains.GetGrain<IPlayerGrain>("lb-zed").Ping(null);
        }

        await Grains.GetGrain<IPlayerGrain>("lb-amy").Ping(null);
        await Grains.GetGrain<IPlayerGrain>("lb-bea").Ping(null);

        var top = await Grains.GetGrain<ILeaderboardGrain>(LeaderboardGrain.Key).Top(1000);
        var mine = top.Where(r => r.Player.StartsWith("lb-", StringComparison.Ordinal)).ToList();

        Assert.Equal(["lb-zed", "lb-amy", "lb-bea"], mine.Select(r => r.Player));
        Assert.Equal(3, mine[0].Count);
    }

    [Fact]
    public async Task State_survives_grain_deactivation()
    {
        var player = Grains.GetGrain<IPlayerGrain>("grain-durable");
        await player.Ping("kept");

        // Force every activation off the silo, so the next call reads from storage.
        var management = Grains.GetGrain<IManagementGrain>(0);
        await management.ForceActivationCollection(TimeSpan.Zero, TestContext.Current.CancellationToken);

        var snapshot = await player.GetSnapshot();
        Assert.Equal(1, snapshot.Count);
        Assert.Equal("kept", snapshot.LastMessage);
    }
}
