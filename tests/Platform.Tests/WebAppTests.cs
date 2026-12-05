using System.Net;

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
}
