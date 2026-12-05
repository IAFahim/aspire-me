using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using PingPong.Contracts;
using Platform.Cli;

namespace PingPong.Tests;

/// <summary>
/// Starts the real platform host (silo + HTTP API, localhost clustering, in-memory storage) and drives it with the
/// CLI's own <see cref="PlatApi"/> and the same routes the CLI uses, so the CLI-to-API contract is tested end to end.
/// </summary>
public sealed class HostFactory : WebApplicationFactory<Program>
{
    public const string Key = "test-operator-key-0123";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Platform:ApiKey", Key);
        // Ports that will not collide with the grain test cluster, Platform.Tests or a dev host on this machine.
        builder.UseSetting("Platform:Orleans:SiloPort", "21111");
        builder.UseSetting("Platform:Orleans:GatewayPort", "40000");
    }

    public HttpClient SignedIn()
    {
        var http = CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", Key);
        return http;
    }
}

public sealed class ApiTests(HostFactory factory) : IClassFixture<HostFactory>
{
    private static readonly ContractsJson Json = ContractsJson.Default;
    private PlatApi Api() => new(factory.SignedIn());
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Cli_client_plays_a_full_game()
    {
        var api = Api();

        var pong = await api.PostAsync(Routes.Ping("api-ann"), new PingRequest("serve"), Json.PingRequest, Json.PongResponse, Ct);
        Assert.Equal("pong: serve", pong.Reply);
        Assert.Equal(1, pong.Count);

        var rally = await api.PostAsync(Routes.Rally("api-ann"), new RallyRequest(4), Json.RallyRequest, Json.RallyResponse, Ct);
        Assert.Equal(5, rally.Count);

        var stats = await api.FindAsync(Routes.Player("api-ann"), Json.PlayerResponse, Ct);
        Assert.NotNull(stats);
        Assert.Equal(5, stats.Count);
        Assert.Equal("rally 4/4", stats.LastMessage);

        var board = await api.GetAsync($"{Routes.Players}?top=100", Json.LeaderboardResponse, Ct);
        Assert.Contains(board.Players, p => p is { Player: "api-ann", Count: 5 });

        await api.SendAsync(HttpMethod.Delete, Routes.Player("api-ann"), Ct);
        Assert.Null(await api.FindAsync(Routes.Player("api-ann"), Json.PlayerResponse, Ct));
    }

    [Fact]
    public async Task Unknown_player_is_404()
    {
        var response = await factory.SignedIn().GetAsync(Routes.Player("api-nobody"), Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("slash/name")]
    public async Task Bad_player_names_are_rejected_with_a_readable_error(string player)
    {
        var ex = await Assert.ThrowsAsync<ApiException>(() =>
            Api().PostAsync(Routes.Ping(player), new PingRequest(null), Json.PingRequest, Json.PongResponse, Ct));
        Assert.Contains(ex.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.NotFound });
    }

    [Fact]
    public async Task Rally_hits_are_bounded()
    {
        var ex = await Assert.ThrowsAsync<ApiException>(() =>
            Api().PostAsync(Routes.Rally("api-bounds"), new RallyRequest(0), Json.RallyRequest, Json.RallyResponse, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        Assert.Contains("between 1 and", ex.Message);
    }

    [Fact]
    public async Task Everything_needs_the_operator_key()
    {
        var anonymous = new PlatApi(factory.CreateClient());
        var noKey = await Assert.ThrowsAsync<ApiException>(() => anonymous.GetAsync(Routes.OpsInfo, Json.ServerInfoResponse, Ct));
        Assert.Equal(HttpStatusCode.Unauthorized, noKey.StatusCode);

        var info = await Api().GetAsync(Routes.OpsInfo, Json.ServerInfoResponse, Ct);
        Assert.Equal("localhost", info.Clustering);
        Assert.Equal("in-memory", info.Storage);
        Assert.Equal("pingpong", info.ServiceId);
    }

    [Fact]
    public async Task Reset_all_resets_every_player()
    {
        var api = Api();
        await api.PostAsync(Routes.Ping("api-reset-1"), new PingRequest(null), Json.PingRequest, Json.PongResponse, Ct);
        var result = await api.PostAsync(Routes.OpsResetAll, Json.ResetAllResponse, Ct);
        Assert.True(result.PlayersReset >= 1);
        Assert.Null(await api.FindAsync(Routes.Player("api-reset-1"), Json.PlayerResponse, Ct));
    }

    [Fact]
    public async Task Ping_body_is_optional()
    {
        var response = await factory.SignedIn().PostAsJsonAsync(Routes.Ping("api-nobody-body"), new { }, Ct);
        response.EnsureSuccessStatusCode();
        var pong = await response.Content.ReadFromJsonAsync(Json.PongResponse, Ct);
        Assert.Equal("pong", pong!.Reply);
    }
}
