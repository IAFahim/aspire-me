using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Platform.Tests;

public sealed class WebAppTests(TestHost host) : IClassFixture<TestHost>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/")]
    [InlineData("/sign-in")]
    [InlineData("/pingpong/players/alice")]
    public async Task Pages_of_the_web_app_open_without_signing_in(string path)
    {
        var response = await host.CreateClient().GetAsync(path, Ct);
        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(response.Content.Headers.ContentType?.MediaType, new[] { "text/html", "text/plain" });
    }

    [Fact]
    public async Task Unknown_api_routes_still_need_a_session()
    {
        var response = await host.CreateClient().GetAsync("/api/nothing-here", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_api_routes_are_404_problems_once_signed_in()
    {
        var response = await host.SignedIn().GetAsync("/api/nothing-here", Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_missing_static_file_is_404_not_401()
    {
        var response = await host.CreateClient().GetAsync("/assets/missing.js", Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_built_static_file_is_served_ahead_of_the_page_fallback()
    {
        var webRoot = host.Services.GetRequiredService<IWebHostEnvironment>().WebRootFileProvider;
        Assert.SkipWhen(!webRoot.GetFileInfo("favicon.svg").Exists, "The web app is not built: run npm run build first");
        var response = await host.CreateClient().GetAsync("/favicon.svg", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/svg+xml", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Sign_in_methods_are_public_and_say_whether_accounts_work()
    {
        var response = await host.CreateClient().GetAsync("/api/sign-in", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("""{"key":true,"password":false}""", await response.Content.ReadAsStringAsync(Ct));
    }
}
