using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Platform.Tests;

public sealed class SignInTests(TestHost host) : IClassFixture<TestHost>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // No automatic cookie handling: each test sets exactly the headers it means to.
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
        Assert.Equal(["pingpong"], platform!.Modules);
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

    private async Task<string> SignInAsync()
    {
        var response = await Browser().PostAsJsonAsync("/api/session", new { key = TestHost.Key }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return response.Headers.GetValues("Set-Cookie").Single();
    }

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
}
