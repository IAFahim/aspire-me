using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using PingPong.Cli.Api;
using PingPong.Contracts;

namespace PingPong.Tests;

/// <summary>
/// Starts the real Host (silo + HTTP API, localhost clustering, in-memory storage) and drives it
/// with the CLI's own API client, so the CLI-to-API contract is tested end to end.
/// </summary>
public sealed class HostFactory : WebApplicationFactory<Program>
{
    public const string AdminKey = "test-admin-key";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("PingPong:AdminKey", AdminKey);
        // Ports that will not collide with the grain test cluster or a dev host on this machine.
        builder.UseSetting("PingPong:SiloPort", "21111");
        builder.UseSetting("PingPong:GatewayPort", "40000");
    }
}

public sealed class ApiTests(HostFactory factory) : IClassFixture<HostFactory>
{
    private PingPongApiClient Client(string? adminKey = null) => new(factory.CreateClient(), adminKey);

    [Fact]
    public async Task Cli_client_plays_a_full_game()
    {
        var api = Client(HostFactory.AdminKey);
        var ct = TestContext.Current.CancellationToken;

        var pong = await api.PingAsync("api-ann", "serve", ct);
        Assert.Equal("pong: serve", pong.Reply);
        Assert.Equal(1, pong.Count);

        var rally = await api.RallyAsync("api-ann", 4, ct);
        Assert.Equal(5, rally.Count);

        var stats = await api.GetPlayerAsync("api-ann", ct);
        Assert.NotNull(stats);
        Assert.Equal(5, stats.Count);
        Assert.Equal("rally 4/4", stats.LastMessage);

        var board = await api.LeaderboardAsync(100, ct);
        Assert.Contains(board.Players, p => p is { Player: "api-ann", Count: 5 });

        await api.ResetPlayerAsync("api-ann", ct);
        Assert.Null(await api.GetPlayerAsync("api-ann", ct));
    }

    [Fact]
    public async Task Unknown_player_is_404()
    {
        var response = await factory.CreateClient().GetAsync(Routes.Player("api-nobody"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("slash/name")]
    public async Task Bad_player_names_are_rejected_with_a_readable_error(string player)
    {
        var ex = await Assert.ThrowsAsync<ApiException>(() => Client().PingAsync(player, null, TestContext.Current.CancellationToken));
        Assert.Contains(ex.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.NotFound });
    }

    [Fact]
    public async Task Rally_hits_are_bounded()
    {
        var ex = await Assert.ThrowsAsync<ApiException>(() => Client().RallyAsync("api-bounds", 0, TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        Assert.Contains("between 1 and", ex.Message);
    }

    [Fact]
    public async Task Ops_needs_the_admin_key()
    {
        var ct = TestContext.Current.CancellationToken;
        var noKey = await Assert.ThrowsAsync<ApiException>(() => Client().ServerInfoAsync(ct));
        Assert.Equal(HttpStatusCode.Unauthorized, noKey.StatusCode);

        var wrong = await Assert.ThrowsAsync<ApiException>(() => Client("wrong").ServerInfoAsync(ct));
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        var info = await Client(HostFactory.AdminKey).ServerInfoAsync(ct);
        Assert.Equal("localhost", info.Clustering);
        Assert.Equal("in-memory", info.Storage);
    }

    [Fact]
    public async Task Health_endpoints_answer()
    {
        var http = factory.CreateClient();
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal("Healthy", await http.GetStringAsync("/health", ct));
        Assert.Equal("Healthy", await http.GetStringAsync("/alive", ct));
    }

    [Fact]
    public async Task Ping_body_is_optional()
    {
        var response = await factory.CreateClient().PostAsJsonAsync(Routes.Ping("api-nobody-body"), new { }, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var pong = await response.Content.ReadFromJsonAsync<PongResponse>(TestContext.Current.CancellationToken);
        Assert.Equal("pong", pong!.Reply);
    }
}
