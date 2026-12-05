using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsCheck;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using PingPong.Cli;
using PingPong.Core;
using Platform.Cli;
using Platform.Core;
using Platform.Modules;

namespace PingPong.Tests;

public sealed class HostFactory : WebApplicationFactory<Program>
{
    public const string Key = "test-operator-key-0123";
    public const string AgentToken = "agent-token-for-bot-0123";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Platform:ApiKey", Key);
        builder.UseSetting("Platform:Modules", "pingpong");
        builder.UseSetting("Platform:Orleans:SiloPort", "21111");
        builder.UseSetting("Platform:Orleans:GatewayPort", "40000");
        builder.UseSetting("Platform:Modules", "pingpong");
        builder.ConfigureTestServices(services => services.AddSingleton<IAgentTokens, OneAgent>());
    }

    public HttpClient With(string token)
    {
        var http = CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return http;
    }

    public PingPongHttp Remote() => new(new PlatHttp(With(Key)));

    sealed class OneAgent : IAgentTokens
    {
        public Task<AgentToken?> Find(string digest, CancellationToken ct) =>
            Task.FromResult(digest == Platform.Host.Tokens.DigestHex(AgentToken) ? new AgentToken("bot", "test", DateTimeOffset.MaxValue) : null);

        public Task Issue(string digest, AgentToken token, CancellationToken ct) => Task.CompletedTask;

        public Task<int> Revoke(string account, string label, CancellationToken ct) => Task.FromResult(0);
    }
}

public sealed class ApiTests(HostFactory factory) : IClassFixture<HostFactory>
{
    static readonly string?[] Notes = [null, " hi ", new string('m', 201)];

    static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Remote_and_local_bindings_agree_on_every_answer()
    {
        var steps = Gen.Select(Gen.Int[0, 4], Gen.Int[0, 3], Gen.Int[-1, 1001], Gen.Int[0, 2].Select(i => Notes[i]));
        await steps.Array[1, 12].SampleAsync(async script =>
        {
            var prefix = "d" + Guid.NewGuid().ToString("N")[..8] + "-";
            var local = Local.Ops();
            var remote = factory.Remote();
            foreach (var (verb, who, hits, message) in script)
            {
                var player = who == 3 ? "bad name" : prefix + who;
                Assert.Equal(await Run(local, verb, player, hits, message, prefix), await Run(remote, verb, player, hits, message, prefix));
            }
        }, iter: 25, threads: 1);
    }

    static async Task<string> Run(IPingPong ops, int verb, string player, int hits, string? message, string prefix) => verb switch
    {
        0 => Show(await ops.Ping(Local.Admin, player, message, Ct), p => p.Player + "|" + p.Reply + "|" + p.Count),
        1 => Show(await ops.Rally(Local.Admin, player, Math.Clamp(hits, 0, 1001) % 40, Ct), r => r.Player + "|" + r.Hits + "|" + r.Count),
        2 => Show(await ops.Get(Local.Admin, player, Ct), p => p.Name + "|" + p.Count + "|" + p.LastMessage),
        3 => Show(await ops.Remove(Local.Admin, player, Ct), _ => "done"),
        _ => Show(await ops.Top(Local.Admin, hits is >= 1 and <= Game.MaxTop ? Game.MaxTop : hits, Ct), b => string.Join(",", b.Players.Where(e => e.Player.StartsWith(prefix, StringComparison.Ordinal)).Select(e => e.Player + "=" + e.Count))),
    };

    static string Show<T>(Result<T> result, Func<T, string> value) =>
        result.Ok ? "ok " + value(result.Value!) : "no " + string.Join(";", result.Errors.Select(e => e.Fault + ":" + e.Field + ":" + e.Code));

    [Fact]
    public async Task Status_codes_follow_the_worst_fault()
    {
        var http = factory.With(HostFactory.Key);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/pingpong/players/api-nobody", Ct)).StatusCode);
        var bad = await http.PostAsJsonAsync("/api/pingpong/players/bad%20name/rally", new { hits = 0 }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var problem = await bad.Content.ReadFromJsonAsync<JsonObject>(Ct);
        Assert.Equal("name", problem!["codes"]!["player"]![0]!.GetValue<string>());
        Assert.Equal("range", problem["codes"]!["hits"]![0]!.GetValue<string>());
    }

    [Fact]
    public async Task Ping_needs_no_body()
    {
        var response = await factory.With(HostFactory.Key).PostAsync("/api/pingpong/players/api-nobody-body/ping", null, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("pong", (await response.Content.ReadFromJsonAsync(PingPongJson.Default.Pong, Ct))!.Reply);
    }

    [Fact]
    public async Task Everything_needs_a_caller()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/pingpong/ops/info", Ct)).StatusCode);
        var info = await factory.Remote().Info(Local.Admin, Ct);
        Assert.Equal(("host", "in-memory"), (info.Value!.Binding, info.Value.Storage));
    }

    [Fact]
    public async Task An_agent_sees_only_the_tools_its_roles_allow()
    {
        var tools = await Mcp("tools/list", new JsonObject());
        var names = tools["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToList();
        Assert.Contains("pingpong_ping", names);
        Assert.DoesNotContain("pingpong_remove", names);
    }

    [Fact]
    public async Task An_agent_plays_through_mcp_and_cannot_remove()
    {
        var ping = await Mcp("tools/call", new JsonObject { ["name"] = "pingpong_ping", ["arguments"] = new JsonObject { ["player"] = "mcp-bot", ["message"] = "hi" } });
        Assert.Equal("pong: hi", ping["result"]!["structuredContent"]!["reply"]!.GetValue<string>());

        var remove = await Mcp("tools/call", new JsonObject { ["name"] = "pingpong_remove", ["arguments"] = new JsonObject { ["player"] = "mcp-bot" } });
        Assert.True(remove["result"]!["isError"]!.GetValue<bool>());
        Assert.True((await factory.Remote().Get(Local.Admin, "mcp-bot", Ct)).Ok);
    }

    [Fact]
    public async Task The_leaderboard_tool_carries_an_a2ui_surface()
    {
        await factory.Remote().Ping(Local.Admin, "a2ui-ann", null, Ct);
        var call = await Mcp("tools/call", new JsonObject { ["name"] = "pingpong_leaderboard", ["arguments"] = new JsonObject { ["top"] = 1000 } });
        var result = call["result"]!;
        Assert.Equal("a2ui://pingpong/leaderboard", result["_meta"]!["ui"]!["resourceUri"]!.GetValue<string>());
        Assert.Contains(result["content"]!.AsArray(), c => c!["type"]!.GetValue<string>() == "resource");

        var template = await Mcp("resources/read", new JsonObject { ["uri"] = "a2ui://pingpong/leaderboard" });
        var messages = JsonNode.Parse(template["result"]!["contents"]![0]!["text"]!.GetValue<string>())!.AsArray();
        Assert.Equal("https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json", messages[0]!["createSurface"]!["catalogId"]!.GetValue<string>());
    }

    [Fact]
    public async Task Changes_reach_the_event_stream_as_hints()
    {
        using var stream = await factory.With(HostFactory.Key).GetStreamAsync("/api/events", Ct);
        using var reader = new StreamReader(stream);
        Assert.Equal("event: hello", await reader.ReadLineAsync(Ct));
        await factory.Remote().Ping(Local.Admin, "sse-ann", null, Ct);
        string? line;
        while ((line = await reader.ReadLineAsync(Ct)) is not null && !line.Contains("sse-ann", StringComparison.Ordinal))
        {
        }

        Assert.NotNull(line);
        Assert.Contains("\"module\":\"pingpong\"", line);
    }

    async Task<JsonNode> Mcp(string method, JsonObject parameters)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = method, ["params"] = parameters }),
        };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        var response = await factory.With(HostFactory.AgentToken).SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Ct);
        var json = body.StartsWith('{') ? body : body.Split('\n').Last(l => l.StartsWith("data: ", StringComparison.Ordinal))[6..];
        return JsonNode.Parse(json)!;
    }
}
