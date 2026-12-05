using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CsCheck;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Office.Cli;
using Office.Core;
using Platform.Cli;
using Platform.Core;
using Platform.Modules;

namespace Office.Tests;

public sealed class OfficeHost : WebApplicationFactory<Program>
{
    public const string Key = "office-operator-key-0123";
    public static readonly string Run = Guid.NewGuid().ToString("N")[..6];
    public static readonly Agent Ann = new("ann-" + Run, "token-ann-" + Run + "-0123456789", []);
    public static readonly Agent Boss = new("boss-" + Run, "token-boss-" + Run + "-0123456789", [Staff.Approver]);
    public static readonly Agent Admin = new("admin-" + Run, "token-admin-" + Run + "-0123456789", [Staff.Admin]);
    static readonly ImmutableArray<Agent> Agents = [Ann, Boss, Admin];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Platform:ApiKey", Key);
        builder.UseSetting("Platform:Orleans:SiloPort", "21113");
        builder.UseSetting("Platform:Orleans:GatewayPort", "40002");
        if (!Db.Missing)
        {
            builder.UseSetting("ConnectionStrings:platform-server", Db.Server);
            builder.UseSetting(Platform.Sql.Logins.SecretKey, Db.Secret);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAgentTokens, Tokens>();
            services.AddSingleton<IIdentityProvider, Directory>();
        });
    }

    public HttpClient With(string token)
    {
        var http = CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return http;
    }

    public IOffice Remote(string token = Key) => new OfficeHttp(new PlatHttp(With(token)));

    public sealed record Agent(string Account, string Token, ImmutableArray<string> Roles);

    sealed class Tokens : IAgentTokens
    {
        public Task<AgentToken?> Find(string digest, CancellationToken ct) =>
            Task.FromResult(Agents.FirstOrDefault(a => Platform.Host.Tokens.DigestHex(a.Token) == digest) is { } agent
                ? new AgentToken(agent.Account, "test", DateTimeOffset.MaxValue)
                : null);

        public Task Issue(string digest, AgentToken token, CancellationToken ct) => Task.CompletedTask;

        public Task<int> Revoke(string account, string label, CancellationToken ct) => Task.FromResult(0);
    }

    sealed class Directory : IIdentityProvider
    {
        public Task<bool> SignIn(string account, string password, CancellationToken ct) => Task.FromResult(false);

        public Task<ImmutableArray<string>> Roles(string account, CancellationToken ct) =>
            Task.FromResult(Agents.FirstOrDefault(a => a.Account == account)?.Roles ?? []);

        public Task<Apps> Apps(string account, CancellationToken ct) => Task.FromResult(Platform.Modules.Apps.All);
    }
}

public sealed class ApiTests(OfficeHost host) : IClassFixture<OfficeHost>
{
    static readonly DateOnly Monday = new(2027, 6, 7);

    static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Ops_over_postgres_and_http_against_the_host_give_equal_results()
    {
        Assert.SkipWhen(Db.Missing, Db.Why);
        var remote = host.Remote();
        await Step.Scripts.SampleAsync(async script =>
        {
            var local = new Run(Local.Prefix(), Monday);
            var other = new Run(Local.Prefix(), Monday);
            var ops = Local.Ops(Db.Store());
            foreach (var step in script)
            {
                Assert.Equal((await local.Do(ops, Local.Operator, step, Ct)).Full, (await other.Do(remote, Local.Operator, step, Ct)).Full);
            }
        }, iter: 40, threads: 1);
    }

    [Fact]
    public async Task Status_codes_follow_the_worst_fault()
    {
        var http = host.With(OfficeHost.Key);
        var bad = await http.PostAsJsonAsync("/api/office/people", new { account = "bad name", displayName = "", team = "t", email = "x" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var problem = await bad.Content.ReadFromJsonAsync<JsonObject>(Ct);
        Assert.Equal("name", problem!["codes"]!["account"]![0]!.GetValue<string>());
        Assert.Equal("length", problem["codes"]!["displayName"]![0]!.GetValue<string>());
        Assert.Equal("email", problem["codes"]!["email"]![0]!.GetValue<string>());

        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/office/people/nobody-" + OfficeHost.Run, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.PostAsync("/api/office/leave/" + Guid.CreateVersion7() + "/approve", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/api/office/leave?status=lost", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.CreateClient().GetAsync("/api/office/people", Ct)).StatusCode);
    }

    [Fact]
    public async Task Writes_answer_created_with_a_location_and_repeats_answer_conflict()
    {
        var http = host.With(OfficeHost.Key);
        var account = "loc-" + Guid.NewGuid().ToString("N")[..8];
        var person = new { account, displayName = "Lou Cation", team = "ops", email = "lou@example.org" };
        var created = await http.PostAsJsonAsync("/api/office/people", person, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("/api/office/people/" + account, created.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync("/api/office/people", person, Ct)).StatusCode);

        var leave = await http.PostAsJsonAsync("/api/office/leave", new { account, from = "2027-06-08", to = "2027-06-09", kind = "holiday" }, Ct);
        var id = (await leave.Content.ReadFromJsonAsync(OfficeJson.Default.Leave, Ct))!.Id;
        Assert.Equal(HttpStatusCode.OK, (await http.PostAsync("/api/office/leave/" + id + "/decline", null, Ct)).StatusCode);
        var again = await http.PostAsync("/api/office/leave/" + id + "/approve", null, Ct);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("decided", (await again.Content.ReadFromJsonAsync<JsonObject>(Ct))!["codes"]!["id"]![0]!.GetValue<string>());

        var tag = "LOC-" + Guid.NewGuid().ToString("N")[..6];
        Assert.Equal(HttpStatusCode.Created, (await http.PostAsJsonAsync("/api/office/assets", new { tag, kind = "phone" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.PostAsync("/api/office/assets/" + tag + "/assign?account=" + account, null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsync("/api/office/assets/" + tag + "/assign?account=" + account, null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.PostAsync("/api/office/assets/" + tag + "/return", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsync("/api/office/assets/" + tag + "/return", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task Roles_decide_who_may_write_and_anyone_signed_in_may_read()
    {
        await EnsurePeople();
        var ann = host.Remote(OfficeHost.Ann.Token);
        var boss = host.Remote(OfficeHost.Boss.Token);
        var admin = host.Remote(OfficeHost.Admin.Token);
        var nobody = Caller.Operator;

        Assert.True((await ann.People(nobody, null, Ct)).Ok);
        Assert.Equal(Fault.Forbidden, Worst(await ann.AddPerson(nobody, new NewPerson("x-" + OfficeHost.Run, "X", "t", "x@example.org"), Ct)));
        Assert.Equal(Fault.Forbidden, Worst(await boss.AddAsset(nobody, new NewAsset("X-" + OfficeHost.Run, AssetKind.Phone), Ct)));

        var own = await ann.RequestLeave(nobody, new NewLeave(OfficeHost.Ann.Account, Monday, Monday.AddDays(1), LeaveKind.Holiday, "beach"), Ct);
        Assert.True(own.Ok);
        Assert.Equal(Fault.Forbidden, Worst(await ann.RequestLeave(nobody, new NewLeave(OfficeHost.Boss.Account, Monday, Monday, LeaveKind.Sick, null), Ct)));
        Assert.True((await admin.RequestLeave(nobody, new NewLeave(OfficeHost.Boss.Account, Monday, Monday, LeaveKind.Sick, null), Ct)).Ok);

        Assert.Equal(Fault.Forbidden, Worst(await ann.Approve(nobody, own.Value!.Id, Ct)));
        Assert.Equal(Fault.Forbidden, Worst(await admin.Approve(nobody, own.Value!.Id, Ct)));
        var approved = await boss.Approve(nobody, own.Value!.Id, Ct);
        Assert.Equal((LeaveStatus.Approved, OfficeHost.Boss.Account), (approved.Value!.Status, approved.Value.DecidedBy));

        var week = await ann.OutThisWeek(nobody, Monday.AddDays(3), Ct);
        Assert.Contains(week.Value!.People, a => a.Account == OfficeHost.Ann.Account && a.Initials == "AR");
    }

    [Fact]
    public async Task An_agent_sees_only_the_tools_its_roles_allow()
    {
        var ann = await ToolNames(OfficeHost.Ann.Token);
        Assert.Contains("office_people", ann);
        Assert.Contains("office_leave_request", ann);
        Assert.Contains("office_out_this_week", ann);
        Assert.DoesNotContain(ann, n => n is "office_person_add" or "office_person_change" or "office_leave_approve" or "office_leave_decline"
            or "office_asset_add" or "office_asset_assign" or "office_asset_return");

        var boss = await ToolNames(OfficeHost.Boss.Token);
        Assert.Contains("office_leave_approve", boss);
        Assert.DoesNotContain("office_asset_assign", boss);

        var admin = await ToolNames(OfficeHost.Admin.Token);
        Assert.Contains("office_asset_assign", admin);
        Assert.DoesNotContain("office_leave_decline", admin);
    }

    [Fact]
    public async Task Every_office_tool_carries_all_four_annotations()
    {
        var list = await Mcp(OfficeHost.Admin.Token, "tools/list", new JsonObject());
        var tools = list["result"]!["tools"]!.AsArray().Where(t => t!["name"]!.GetValue<string>().StartsWith("office_", StringComparison.Ordinal)).ToList();
        Assert.Equal(14, tools.Count);
        Assert.All(tools, t => Assert.All(new[] { "readOnlyHint", "destructiveHint", "idempotentHint", "openWorldHint" }, a => Assert.NotNull(t!["annotations"]![a])));
    }

    [Fact]
    public async Task A_hidden_tool_still_refuses_a_caller_without_the_role()
    {
        var call = await Mcp(OfficeHost.Ann.Token, "tools/call", new JsonObject { ["name"] = "office_leave_approve", ["arguments"] = new JsonObject { ["id"] = Guid.CreateVersion7().ToString() } });
        Assert.True(call["result"]!["isError"]!.GetValue<bool>());
        Assert.Equal("forbidden", call["result"]!["structuredContent"]!["errors"]![0]!["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task Out_this_week_renders_as_an_a2ui_surface_for_agents_and_the_web()
    {
        var call = await Mcp(OfficeHost.Ann.Token, "tools/call", new JsonObject { ["name"] = "office_out_this_week", ["arguments"] = new JsonObject { ["week"] = "2027-06-09" } });
        var result = call["result"]!;
        Assert.Equal("a2ui://office/out-this-week", result["_meta"]!["ui"]!["resourceUri"]!.GetValue<string>());
        Assert.Equal("2027-06-07", result["structuredContent"]!["week"]!.GetValue<string>());
        Assert.Contains(result["content"]!.AsArray(), c => c!["type"]!.GetValue<string>() == "resource");

        var template = await Mcp(OfficeHost.Ann.Token, "resources/read", new JsonObject { ["uri"] = "a2ui://office/out-this-week" });
        var messages = JsonNode.Parse(template["result"]!["contents"]![0]!["text"]!.GetValue<string>())!.AsArray();
        Assert.Equal("https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json", messages[0]!["createSurface"]!["catalogId"]!.GetValue<string>());

        var web = await host.With(OfficeHost.Ann.Token).GetFromJsonAsync<JsonArray>("/api/office/agent/out-this-week?week=2027-06-13", Ct);
        Assert.Equal(["createSurface", "updateComponents", "updateDataModel"], web!.Select(m => m!.AsObject().Single(p => p.Key != "version").Key));
        Assert.Equal("2027-06-13", web![2]!["updateDataModel"]!["value"]!["until"]!.GetValue<string>());
    }

    [Fact]
    public async Task Changes_reach_the_event_stream_as_hints()
    {
        using var stream = await host.With(OfficeHost.Key).GetStreamAsync("/api/events", Ct);
        using var reader = new StreamReader(stream);
        Assert.Equal("event: hello", await reader.ReadLineAsync(Ct));
        var tag = "SSE-" + Guid.NewGuid().ToString("N")[..6];
        await host.Remote().AddAsset(Caller.Operator, new NewAsset(tag, AssetKind.Laptop), Ct);
        string? line;
        while ((line = await reader.ReadLineAsync(Ct)) is not null && !line.Contains(tag, StringComparison.Ordinal))
        {
        }

        Assert.NotNull(line);
        Assert.Contains("\"module\":\"office\"", line);
        Assert.Contains("\"topic\":\"assets\"", line);
    }

    async Task EnsurePeople()
    {
        foreach (var agent in new[] { OfficeHost.Ann, OfficeHost.Boss, OfficeHost.Admin })
        {
            await host.Remote().AddPerson(Caller.Operator, new NewPerson(agent.Account, agent.Account == OfficeHost.Ann.Account ? "Ann Rowe" : agent.Account, "office", "a@example.org"), Ct);
        }
    }

    static Fault Worst<T>(Result<T> result) => result.Errors.Max(e => e.Fault);

    async Task<List<string>> ToolNames(string token) =>
        [.. (await Mcp(token, "tools/list", new JsonObject()))["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>())];

    async Task<JsonNode> Mcp(string token, string method, JsonObject parameters)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = method, ["params"] = parameters }),
        };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        var response = await host.With(token).SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Ct);
        var json = body.StartsWith('{') ? body : body.Split('\n').Last(l => l.StartsWith("data: ", StringComparison.Ordinal))[6..];
        return JsonNode.Parse(json)!;
    }
}
