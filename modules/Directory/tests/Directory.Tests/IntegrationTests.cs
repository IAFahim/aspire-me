using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Directory.Core;
using Platform.Core;

namespace Directory.Tests;

[Collection(OneHost.Name)]
public sealed class IntegrationTests(DirectoryHost host)
{
    const string Password = "Correct-horse-1";

    static Caller Me => Caller.Operator;

    async Task<(string Ou, string Account, string Group)> Company()
    {
        Assert.SkipWhen(Env.Missing, Env.Why);
        var remote = host.Remote();
        var ou = Env.Prefix("o");
        var account = Env.Prefix("u");
        var group = Env.Prefix("g");
        Assert.True((await remote.CreateOu(Me, new NewOu(ou), Env.Ct)).Ok);
        Assert.True((await remote.CreateUser(Me, new NewUser(account, "Ann Test", Password, null, ou), Env.Ct)).Ok);
        Assert.True((await remote.CreateGroup(Me, new NewGroup(group, ou), Env.Ct)).Ok);
        Assert.True((await remote.AddMember(Me, group, new NewMember(Names.UserKind, account), Env.Ct)).Ok);
        return (ou, account, group);
    }

    Task<HttpResponseMessage> SignIn(string account, string password) =>
        host.With(null).PostAsJsonAsync("/api/session", new { account, password, cookie = false }, Env.Ct);

    async Task<HttpClient> Session(string account)
    {
        var response = await SignIn(account, Password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var token = (await response.Content.ReadFromJsonAsync<JsonObject>(Env.Ct))!["token"]!.GetValue<string>();
        return host.With(token);
    }

    async Task<string> AgentToken(string account)
    {
        var session = await Session(account);
        var response = await session.PostAsJsonAsync("/api/tokens", new { label = "test-agent", days = 1 }, Env.Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>(Env.Ct))!["token"]!.GetValue<string>();
    }

    async Task<JsonNode> Mcp(string token, string method, JsonObject parameters)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = method, ["params"] = parameters }),
        };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        var response = await host.With(token).SendAsync(request, Env.Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Env.Ct);
        var json = body.StartsWith('{') ? body : body.Split('\n').Last(l => l.StartsWith("data: ", StringComparison.Ordinal))[6..];
        return JsonNode.Parse(json)!;
    }

    async Task<List<string>> ToolNames(string token) =>
        [.. (await Mcp(token, "tools/list", []))["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>())];

    static string Untraced(string body) => Regex.Replace(body, "\"traceId\":\"[^\"]*\"", "");

    [Fact]
    public async Task A_directory_user_signs_in_with_account_and_password()
    {
        var (_, account, _) = await Company();
        var platform = await (await Session(account)).GetFromJsonAsync<JsonObject>("/api/platform", Env.Ct);
        Assert.Equal(account, platform!["me"]!["account"]!.GetValue<string>());
        Assert.False(platform["me"]!["operator"]!.GetValue<bool>());
        Assert.True(platform["directory"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Every_failed_sign_in_gives_the_same_answer()
    {
        var (_, account, _) = await Company();
        var remote = host.Remote();
        var disabled = Env.Prefix("d");
        var locked = Env.Prefix("k");
        Assert.True((await remote.CreateUser(Me, new NewUser(disabled, "Dee", Password), Env.Ct)).Ok);
        Assert.True((await remote.SetEnabled(Me, disabled, false, Env.Ct)).Ok);
        Assert.True((await remote.CreateUser(Me, new NewUser(locked, "Kay", Password), Env.Ct)).Ok);
        for (var i = 0; i < Lockout.Threshold; i++)
        {
            await SignIn(locked, "wrong-" + i);
        }

        var answers = new[]
        {
            await SignIn(account, "wrong-password"),
            await SignIn(Env.Prefix("n"), Password),
            await SignIn(locked, Password),
            await SignIn(disabled, Password),
            await SignIn("", ""),
        };
        Assert.All(answers, a => Assert.Equal(HttpStatusCode.Unauthorized, a.StatusCode));
        var bodies = await Task.WhenAll(answers.Select(async a => Untraced(await a.Content.ReadAsStringAsync(Env.Ct))));
        Assert.Single(bodies.Distinct());
        Assert.NotNull((await remote.User(Me, locked, Env.Ct)).Value!.User.LockedUntil);
        Assert.True((await remote.Unlock(Me, locked, Env.Ct)).Ok);
        Assert.Equal(HttpStatusCode.OK, (await SignIn(locked, Password)).StatusCode);
    }

    [Fact]
    public async Task The_platform_hides_modules_outside_the_users_apps_and_says_which_policy()
    {
        var (ou, account, _) = await Company();
        var remote = host.Remote();
        var policy = Env.Prefix("p");
        Assert.True((await remote.PutPolicy(Me, policy, new PolicySettings(Apps: ["directory"]), Env.Ct)).Ok);
        Assert.True((await remote.Link(Me, policy, ou, Env.Ct)).Ok);
        var platform = await (await Session(account)).GetFromJsonAsync<JsonObject>("/api/platform", Env.Ct);
        Assert.Equal(["directory"], platform!["modules"]!.AsArray().Select(m => m!.GetValue<string>()));
        var hidden = platform["hidden"]!.AsArray().Single(h => h!["module"]!.GetValue<string>() == "pingpong")!;
        Assert.Equal("Not in your apps.", hidden["reason"]!.GetValue<string>());
        Assert.Equal("policy " + policy + " at " + ou, hidden["source"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_agent_token_reaches_mcp_and_sees_only_what_its_roles_allow_from_the_next_request()
    {
        var (_, account, group) = await Company();
        var token = await AgentToken(account);
        var before = await ToolNames(token);
        Assert.Contains("directory_users", before);
        Assert.DoesNotContain("directory_audit", before);
        Assert.True((await host.Remote().GrantRole(Me, group, Names.Admin, Env.Ct)).Ok);
        Assert.Contains("directory_audit", await ToolNames(token));
        Assert.True((await host.Remote().RemoveMember(Me, group, new NewMember(Names.UserKind, account), Env.Ct)).Ok);
        Assert.DoesNotContain("directory_audit", await ToolNames(token));
    }

    [Fact]
    public async Task Nested_group_roles_reach_the_session_on_the_next_request()
    {
        var (ou, account, group) = await Company();
        var remote = host.Remote();
        var outer = Env.Prefix("g");
        Assert.True((await remote.CreateGroup(Me, new NewGroup(outer, ou), Env.Ct)).Ok);
        Assert.True((await remote.AddMember(Me, outer, new NewMember(Names.GroupKind, group), Env.Ct)).Ok);
        var cycle = await remote.AddMember(Me, group, new NewMember(Names.GroupKind, outer), Env.Ct);
        Assert.Equal("cycle", cycle.Errors.Single().Code);
        var session = await Session(account);
        async Task<List<string>> Roles() => [.. (await session.GetFromJsonAsync<JsonObject>("/api/platform", Env.Ct))!["me"]!["roles"]!.AsArray().Select(r => r!.GetValue<string>())];
        Assert.DoesNotContain("pingpong.admin", await Roles());
        Assert.True((await remote.GrantRole(Me, outer, "pingpong.admin", Env.Ct)).Ok);
        Assert.Contains("pingpong.admin", await Roles());
    }

    [Fact]
    public async Task Signed_in_users_read_but_only_directory_admins_write()
    {
        var (_, account, _) = await Company();
        var session = await Session(account);
        Assert.Equal(HttpStatusCode.OK, (await session.GetAsync("/api/directory/users", Env.Ct)).StatusCode);
        var write = await session.PostAsJsonAsync("/api/directory/groups", new { name = Env.Prefix("x") }, Env.Ct);
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.With(null).GetAsync("/api/directory/users", Env.Ct)).StatusCode);
    }

    [Fact]
    public async Task A_joined_computer_logs_a_user_on_and_records_it()
    {
        var (ou, account, group) = await Company();
        var remote = host.Remote();
        var name = Env.Prefix("pc").ToUpperInvariant()[..9];
        var joined = await remote.Join(Me, new NewComputer(name, null, ou), Env.Ct);
        Assert.True(joined.Ok);
        var anonymous = host.With(null);
        var refused = await anonymous.PostAsJsonAsync("/api/directory/logon", new LogonRequest(name, "wrong-secret", account, Password), Env.Ct);
        var wrongPassword = await anonymous.PostAsJsonAsync("/api/directory/logon", new LogonRequest(name, joined.Value!.Secret, account, "nope-nope"), Env.Ct);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(Untraced(await refused.Content.ReadAsStringAsync(Env.Ct)), Untraced(await wrongPassword.Content.ReadAsStringAsync(Env.Ct)));
        var logon = await anonymous.PostAsJsonAsync("/api/directory/logon", new LogonRequest(name, joined.Value.Secret, account, Password), Env.Ct);
        Assert.Equal(HttpStatusCode.OK, logon.StatusCode);
        var body = (await logon.Content.ReadFromJsonAsync<JsonObject>(Env.Ct))!;
        Assert.Contains(group, body["groups"]!.AsArray().Select(g => g!.GetValue<string>()));
        var computer = await remote.Computer(Me, name, Env.Ct);
        Assert.Equal(account, computer.Value!.LastUser);
        Assert.Contains((await remote.Audit(Me, 50, Env.Ct)).Value!.Entries, e => e.Action == Audit.Logon && e.Ok && e.Subject.Contains(name, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_desk_reaches_agents_as_an_a2ui_surface()
    {
        var (ou, account, _) = await Company();
        var remote = host.Remote();
        var name = Env.Prefix("pc").ToUpperInvariant()[..9];
        var policy = Env.Prefix("p");
        Assert.True((await remote.Join(Me, new NewComputer(name, null, ou), Env.Ct)).Ok);
        Assert.True((await remote.PutPolicy(Me, policy, new PolicySettings(Apps: ["pingpong"]), Env.Ct)).Ok);
        Assert.True((await remote.Link(Me, policy, ou, Env.Ct)).Ok);

        var payload = await host.With(DirectoryHost.Key).GetFromJsonAsync<JsonNode>($"/api/directory/agent/desk?computer={name}&user={account}", Env.Ct);
        Assert.Equal("desk", payload![0]!["createSurface"]!["surfaceId"]!.GetValue<string>());
        Assert.Contains(account, payload.ToJsonString(), StringComparison.Ordinal);

        var token = await AgentToken(account);
        var call = await Mcp(token, "tools/call", new JsonObject { ["name"] = "directory_desk", ["arguments"] = new JsonObject { ["computer"] = name, ["user"] = account } });
        var result = call["result"]!;
        Assert.Equal("a2ui://directory/desk", result["_meta"]!["ui"]!["resourceUri"]!.GetValue<string>());
        Assert.Equal(["pingpong"], result["structuredContent"]!["usable"]!.AsArray().Select(m => m!.GetValue<string>()));
        var template = await Mcp(token, "resources/read", new JsonObject { ["uri"] = "a2ui://directory/desk" });
        var messages = JsonNode.Parse(template["result"]!["contents"]![0]!["text"]!.GetValue<string>())!.AsArray();
        Assert.Equal("https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json", messages[0]!["createSurface"]!["catalogId"]!.GetValue<string>());
    }

    [Fact]
    public async Task Export_prints_ldif_for_the_whole_tree()
    {
        var (ou, account, group) = await Company();
        var export = await host.Remote().Export(Me, Env.Ct);
        Assert.Contains("dn: CN=" + account + ",OU=" + ou + ",DC=plat,DC=local", export.Value!.Ldif, StringComparison.Ordinal);
        Assert.Contains("memberOf: CN=" + group + ",OU=" + ou + ",DC=plat,DC=local", export.Value.Ldif, StringComparison.Ordinal);
    }
}
