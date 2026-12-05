using System.Net;
using System.Net.Http.Json;

namespace Platform.Tests;

/// <summary>Platform:Modules decides what a process runs; the API, and through it the web app and CLI, follow.</summary>
public sealed class ModuleSelectionTests(HostWithoutPingPong host) : IClassFixture<HostWithoutPingPong>
{
    [Fact]
    public async Task A_module_left_out_is_not_listed_and_its_routes_are_gone()
    {
        var http = host.SignedIn();
        var ct = TestContext.Current.CancellationToken;

        var platform = await http.GetFromJsonAsync<PlatformDto>("/api/platform", ct);
        Assert.DoesNotContain("pingpong", platform!.Modules);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/pingpong/players", ct)).StatusCode);
    }

    [Fact]
    public void An_unknown_module_name_stops_the_host()
    {
        using var host = new HostWithUnknownModule();
        var error = Assert.Throws<InvalidOperationException>(() => host.CreateClient());
        Assert.Contains("ofice", error.Message);
    }

    private sealed record PlatformDto(string[] Modules, string Environment);
}
