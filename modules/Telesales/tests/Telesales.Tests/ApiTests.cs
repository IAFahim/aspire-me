using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Platform.Core;
using Telesales.Core;

namespace Telesales.Tests;

[Collection(HostGroup.Name)]
public sealed class ApiTests(TelesalesHost host)
{
    static CancellationToken Ct => Local.Ct;

    async Task<(string Run, Campaign Campaign, Lead Lead)> Seed()
    {
        var run = Callers.Run();
        var ops = host.Remote();
        var campaign = (await ops.AddCampaign(Caller.Operator, new CampaignRequest(run + "api"), Ct)).Value!;
        var lead = (await ops.AddLead(Caller.Operator, new LeadRequest(campaign.Id, "Ann", "Acme", "+1 555 0100"), Ct)).Value!;
        return (run, campaign, lead);
    }

    static async Task<JsonObject> Problem(HttpResponseMessage response) => (await response.Content.ReadFromJsonAsync<JsonObject>(Ct))!;

    [Fact]
    public async Task Bad_input_is_400_with_a_code_per_field()
    {
        var (_, campaign, _) = await Seed();
        var response = await host.Operator().PostAsJsonAsync("/api/telesales/leads", new { campaign = campaign.Id, name = " ", phone = "call me" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await Problem(response);
        Assert.Equal("required", problem["codes"]!["name"]![0]!.GetValue<string>());
        Assert.Equal("phone", problem["codes"]!["phone"]![0]!.GetValue<string>());

        var call = await host.Operator().PostAsJsonAsync("/api/telesales/calls?agent=ann", new { lead = Guid.NewGuid(), outcome = "callback", seconds = -1 }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, call.StatusCode);
        var codes = (await Problem(call))["codes"]!.AsObject();
        Assert.Equal(["callbackAt", "seconds"], codes.Select(c => c.Key).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Missing_things_are_404()
    {
        var http = host.Operator();
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/telesales/leads/" + Guid.NewGuid(), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/telesales/campaigns/" + Guid.NewGuid(), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.PostAsync("/api/telesales/agent/next?agent=nobody-here&campaign=" + Guid.NewGuid(), null, Ct)).StatusCode);
        var orphan = await http.PostAsJsonAsync("/api/telesales/leads", new { campaign = Guid.NewGuid(), name = "Bo", phone = "555 0101" }, Ct);
        Assert.Equal("campaign", (await Problem(orphan))["codes"]!.AsObject().Single().Key);
        Assert.Equal(HttpStatusCode.NotFound, orphan.StatusCode);
    }

    [Fact]
    public async Task Logging_without_holding_the_lease_is_409_and_so_is_a_taken_name()
    {
        var (run, campaign, lead) = await Seed();
        var http = host.As(Callers.Agent(run + "bea"));
        var response = await http.PostAsJsonAsync("/api/telesales/calls", new { lead = lead.Id, outcome = "connected", seconds = 10 }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("not_held", (await Problem(response))["codes"]!["lead"]![0]!.GetValue<string>());

        var other = host.As(Callers.Agent(run + "cy"));
        Assert.Equal(HttpStatusCode.OK, (await other.PostAsync("/api/telesales/agent/next?campaign=" + campaign.Id, null, Ct)).StatusCode);
        var stolen = await http.PostAsJsonAsync("/api/telesales/calls", new { lead = lead.Id, outcome = "won", seconds = 10 }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stolen.StatusCode);

        var twice = await host.Operator().PostAsJsonAsync("/api/telesales/campaigns", new { name = campaign.Name }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
    }

    [Fact]
    public async Task Roles_are_enforced_with_403()
    {
        var (run, campaign, _) = await Seed();
        var agent = host.As(Callers.Agent(run + "dee"));
        var nobody = host.As(Callers.Nobody(run + "eve"));

        var acting = await agent.PostAsync("/api/telesales/agent/next?agent=" + run + "fay&campaign=" + campaign.Id, null, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, acting.StatusCode);
        Assert.Equal("acting_as", (await Problem(acting))["codes"]!["agent"]![0]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.GetAsync("/api/telesales/agent/card?agent=" + run + "fay", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.PostAsJsonAsync("/api/telesales/campaigns", new { name = run + "x" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.GetAsync("/api/telesales/audit", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await nobody.PostAsync("/api/telesales/agent/next?campaign=" + campaign.Id, null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await nobody.GetAsync("/api/telesales/panel", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await agent.PostAsync("/api/telesales/agent/next?campaign=" + campaign.Id, null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.CreateClient().GetAsync("/api/telesales/campaigns", Ct)).StatusCode);
    }

    [Fact]
    public async Task Every_use_of_agent_is_audited_on_every_door()
    {
        var (run, campaign, lead) = await Seed();
        var boss = run + "lead";
        var alice = run + "alice";
        var http = host.As(Callers.Lead(boss));
        Assert.Equal(HttpStatusCode.OK, (await http.PostAsync("/api/telesales/agent/next?agent=" + alice + "&campaign=" + campaign.Id, null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/telesales/agent/lead-card?agent=" + alice, Ct)).StatusCode);
        await Mcp(Callers.Lead(boss), "tools/call", new JsonObject
        {
            ["name"] = "telesales_log_call",
            ["arguments"] = new JsonObject { ["lead"] = lead.Id.ToString(), ["outcome"] = "won", ["seconds"] = 42, ["agent"] = alice },
        });
        var ops = await Local.Ops();
        Assert.True((await ops.Card(Caller.Operator, alice, Ct)).Ok);
        Assert.True((await http.GetAsync("/api/telesales/agent/card", Ct)).IsSuccessStatusCode);

        Assert.Equal(3, await Db.Scalar("SELECT count(*) FROM acting_audit WHERE actor = @actor AND as_agent = @agent", ("actor", boss), ("agent", alice)));
        Assert.Equal(1, await Db.Scalar("SELECT count(*) FROM acting_audit WHERE actor = @actor AND action = 'log-call' AND subject = @lead", ("actor", boss), ("lead", lead.Id.ToString())));
        Assert.Equal(1, await Db.Scalar("SELECT count(*) FROM acting_audit WHERE actor = 'operator' AND as_agent = @agent AND action = 'card'", ("agent", alice)));
        Assert.Equal(0, await Db.Scalar("SELECT count(*) FROM acting_audit WHERE as_agent = @boss", ("boss", boss)));
        Assert.Equal(LeadStatus.Won, (await ops.Lead(Caller.Operator, lead.Id, Ct)).Value!.Status);
    }

    [Fact]
    public async Task The_lead_card_is_an_a2ui_surface_on_http_and_mcp()
    {
        var (run, campaign, lead) = await Seed();
        var agent = Callers.Agent(run + "gus");
        var http = host.As(agent);
        await http.PostAsync("/api/telesales/agent/next?campaign=" + campaign.Id, null, Ct);
        var messages = JsonNode.Parse(await http.GetStringAsync("/api/telesales/agent/lead-card", Ct))!.AsArray();
        Assert.Equal("https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json", messages[0]!["createSurface"]!["catalogId"]!.GetValue<string>());
        Assert.Equal("lead-card", messages[1]!["updateComponents"]!["surfaceId"]!.GetValue<string>());
        var data = messages[2]!["updateDataModel"]!["value"]!;
        Assert.Equal(("Ann", "Acme", lead.Id.ToString()), (data["headline"]!.GetValue<string>(), data["company"]!.GetValue<string>(), data["lead"]!.GetValue<string>()));
        Assert.Contains("No telephony", data["telephony"]!.GetValue<string>());

        var call = await Mcp(agent, "tools/call", new JsonObject { ["name"] = "telesales_lead_card", ["arguments"] = new JsonObject() });
        Assert.Equal("a2ui://telesales/lead-card", call["result"]!["_meta"]!["ui"]!["resourceUri"]!.GetValue<string>());
        Assert.Equal("Ann", call["result"]!["structuredContent"]!["headline"]!.GetValue<string>());
        var template = await Mcp(agent, "resources/read", new JsonObject { ["uri"] = "a2ui://telesales/lead-card" });
        Assert.Equal(TelesalesTool.Template, template["result"]!["contents"]![0]!["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task Mcp_hides_tools_a_caller_lacks_the_role_for_and_the_operation_still_checks()
    {
        var run = Callers.Run();
        var agentTools = await ToolNames(Callers.Agent(run + "hal"));
        Assert.Contains("telesales_next", agentTools);
        Assert.Contains("telesales_log_call", agentTools);
        Assert.Contains("telesales_panel", agentTools);
        Assert.DoesNotContain("telesales_campaign_add", agentTools);
        Assert.DoesNotContain("telesales_lead_add", agentTools);
        Assert.DoesNotContain("telesales_audit", agentTools);

        var nobodyTools = await ToolNames(Callers.Nobody(run + "ivy"));
        Assert.DoesNotContain("telesales_next", nobodyTools);
        Assert.Contains("telesales_campaigns", nobodyTools);

        var leadTools = await ToolNames(Callers.Lead(run + "jo"));
        Assert.Contains("telesales_campaign_add", leadTools);
        Assert.All(leadTools.Where(t => t.StartsWith("telesales_", StringComparison.Ordinal)), t => Assert.Matches("^telesales_[a-z_]+$", t));

        var refused = await Mcp(Callers.Agent(run + "hal"), "tools/call", new JsonObject
        {
            ["name"] = "telesales_next",
            ["arguments"] = new JsonObject { ["agent"] = run + "kim" },
        });
        Assert.True(refused["result"]!["isError"]!.GetValue<bool>());
        var hidden = await Mcp(Callers.Agent(run + "hal"), "tools/call", new JsonObject
        {
            ["name"] = "telesales_campaign_add",
            ["arguments"] = new JsonObject { ["name"] = run + "sneaky" },
        });
        Assert.True(hidden["result"]?["isError"]?.GetValue<bool>() ?? hidden["error"] is not null);
        Assert.Equal(0, await Db.Scalar("SELECT count(*) FROM campaigns WHERE name = @name", ("name", run + "sneaky")));
    }

    [Fact]
    public async Task Every_tool_carries_all_four_annotations()
    {
        var tools = (await Mcp(Callers.Lead(Callers.Run() + "ann"), "tools/list", new JsonObject()))["result"]!["tools"]!.AsArray()
            .Where(t => t!["name"]!.GetValue<string>().StartsWith("telesales_", StringComparison.Ordinal)).ToList();
        Assert.Equal(12, tools.Count);
        Assert.All(tools, t =>
        {
            var hints = t!["annotations"]!.AsObject();
            Assert.All(new[] { "readOnlyHint", "destructiveHint", "idempotentHint", "openWorldHint" }, h => Assert.NotNull(hints[h]));
            Assert.False(hints["openWorldHint"]!.GetValue<bool>());
        });
    }

    async Task<List<string>> ToolNames(Caller caller) =>
        [.. (await Mcp(caller, "tools/list", new JsonObject()))["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>())];

    async Task<JsonNode> Mcp(Caller caller, string method, JsonObject parameters)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = method, ["params"] = parameters }),
        };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        var response = await host.As(caller).SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Ct);
        var json = body.StartsWith('{') ? body : body.Split('\n').Last(l => l.StartsWith("data: ", StringComparison.Ordinal))[6..];
        return JsonNode.Parse(json)!;
    }
}

static class TelesalesTool
{
    public static string Template => Telesales.Mcp.TelesalesTools.LeadCard.Template;
}
