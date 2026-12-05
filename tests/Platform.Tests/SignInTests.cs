using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Platform.Host;

namespace Platform.Tests;

public sealed class SignInTests(TestHost host) : IClassFixture<TestHost>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private HttpClient Browser() => host.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    [Fact]
    public async Task Api_without_a_key_is_401_json_not_a_redirect()
    {
        var response = await host.CreateClient().GetAsync("/api/platform", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task Wrong_bearer_key_is_401()
    {
        var http = host.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", TestHost.Key + "x");
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/platform", Ct)).StatusCode);
    }

    [Fact]
    public async Task Bearer_key_reaches_the_api_and_lists_the_modules_it_runs()
    {
        var platform = await host.SignedIn().GetFromJsonAsync<PlatformDto>("/api/platform", Ct);
        Assert.Contains("pingpong", platform!.Modules);
        Assert.Contains("office", platform.Modules);
    }

    [Fact]
    public async Task Wrong_key_does_not_start_a_session()
    {
        var response = await Browser().PostAsJsonAsync("/api/session", new { key = "nope" }, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Session_cookie_is_httponly_strict_and_scoped_to_api()
    {
        var cookie = await SignInAsync();
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(TestHost.Key, cookie);
    }

    [Fact]
    public async Task Cookie_reads_freely_but_changes_need_this_sites_origin()
    {
        var cookie = Pair(await SignInAsync());
        var http = Browser();

        Assert.Equal(HttpStatusCode.OK, (await Send(http, HttpMethod.Get, "/api/platform", cookie, origin: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(http, HttpMethod.Post, "/api/pingpong/players/x/ping", cookie, origin: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(http, HttpMethod.Post, "/api/pingpong/players/x/ping", cookie, "https://evil.example")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(http, HttpMethod.Post, "/api/pingpong/players/x/ping", cookie, "http://localhost")).StatusCode);
    }

    [Fact]
    public async Task Signing_out_revokes_the_session_on_the_server()
    {
        var cookie = Pair(await SignInAsync());
        var http = Browser();
        Assert.Equal(HttpStatusCode.NoContent, (await Send(http, HttpMethod.Delete, "/api/session", cookie, "http://localhost")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(http, HttpMethod.Get, "/api/platform", cookie, null)).StatusCode);
    }

    [Fact]
    public async Task Unknown_api_route_is_a_json_404_not_the_web_app()
    {
        var response = await host.SignedIn().GetAsync("/api/nothing-here", Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Every_response_carries_the_security_headers()
    {
        var response = await host.CreateClient().GetAsync("/health", Ct);
        var csp = response.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("default-src 'self'", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
    }

    [Fact]
    public async Task Every_failed_sign_in_looks_the_same()
    {
        var badKey = await Browser().PostAsJsonAsync("/api/session", new { key = "nope" }, Ct);
        var unknown = await Browser().PostAsJsonAsync("/api/session", new { account = "nobody", password = "x" }, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(Untraced(await badKey.Content.ReadAsStringAsync(Ct)), Untraced(await unknown.Content.ReadAsStringAsync(Ct)));
    }

    [Fact]
    public async Task Sign_in_from_a_foreign_page_is_refused()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/session") { Content = JsonContent.Create(new { key = TestHost.Key }) };
        request.Headers.Add("Origin", "https://evil.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await Browser().SendAsync(request, Ct)).StatusCode);
    }

    [Fact]
    public async Task Cli_sign_in_returns_a_token_and_sets_no_cookie()
    {
        var response = await Browser().PostAsJsonAsync("/api/session", new { key = TestHost.Key, cookie = false }, Ct);
        var signedIn = await response.Content.ReadFromJsonAsync<SignedInDto>(Ct);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        var http = Browser();
        http.DefaultRequestHeaders.Authorization = new("Bearer", signedIn!.Token);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/platform", Ct)).StatusCode);
    }

    [Fact]
    public async Task Mcp_refuses_the_operator_key()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/list" }) };
        request.Headers.Authorization = new("Bearer", TestHost.Key);
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        Assert.Equal(HttpStatusCode.Forbidden, (await Browser().SendAsync(request, Ct)).StatusCode);
    }

    [Fact]
    public async Task Mcp_refuses_a_foreign_origin_before_anything_else()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = JsonContent.Create(new { }) };
        request.Headers.Add("Origin", "https://evil.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await Browser().SendAsync(request, Ct)).StatusCode);
    }

    [Fact]
    public async Task Health_needs_no_sign_in() =>
        Assert.Equal(HttpStatusCode.OK, (await host.CreateClient().GetAsync("/alive", Ct)).StatusCode);

    private async Task<string> SignInAsync()
    {
        var response = await Browser().PostAsJsonAsync("/api/session", new { key = TestHost.Key }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return response.Headers.GetValues("Set-Cookie").Single();
    }

    private static string Untraced(string body) => System.Text.RegularExpressions.Regex.Replace(body, "\"traceId\":\"[^\"]*\"", "");

    private static string Pair(string setCookie) => setCookie.Split(';')[0];

    private static Task<HttpResponseMessage> Send(HttpClient http, HttpMethod method, string path, string cookie, string? origin)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("Cookie", cookie);
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        if (method == HttpMethod.Post)
        {
            request.Content = JsonContent.Create(new { });
        }

        return http.SendAsync(request, Ct);
    }

    private sealed record PlatformDto(string[] Modules, string Environment);

    private sealed record SignedInDto(string Account, bool Operator, string Token);

    [Theory]
    [InlineData("Alice", "alice")]
    [InlineData("  BOB ", "bob")]
    [InlineData("carol", "carol")]
    public void An_account_signs_in_under_one_spelling(string typed, string canonical) =>
        Assert.Equal(canonical, PlatformApi.Canonical(typed));
}
