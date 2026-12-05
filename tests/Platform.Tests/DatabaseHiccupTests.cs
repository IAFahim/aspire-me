using System.Net;
using Npgsql;
using Platform.Cli;
using Platform.Core;
using Platform.Host;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Platform.Tests;

public sealed class DatabaseHiccupTests
{
    [Theory]
    [InlineData("57P01", true)]
    [InlineData("53300", true)]
    [InlineData("23505", false)]
    [InlineData("42501", false)]
    public void Only_a_passing_database_fault_counts_as_a_hiccup(string state, bool transient) =>
        Assert.Equal(transient, DatabaseHiccup.Transient(new PostgresException("x", "FATAL", "FATAL", state)));

    [Fact]
    public void A_hiccup_wrapped_inside_another_exception_is_still_found() =>
        Assert.True(DatabaseHiccup.Transient(new InvalidOperationException("grain", new PostgresException("x", "FATAL", "FATAL", "57P01"))));

    [Fact]
    public void Anything_else_is_left_to_the_ordinary_handler()
    {
        Assert.False(DatabaseHiccup.Transient(new InvalidOperationException("bug")));
        Assert.False(DatabaseHiccup.Transient(null));
    }

    [Fact]
    public async Task The_host_answers_a_hiccup_with_503_and_asks_to_retry()
    {
        var services = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        http.Response.Body = new MemoryStream();
        var handler = new DatabaseHiccup(services.GetRequiredService<IProblemDetailsService>());

        var handled = await handler.TryHandleAsync(http, new PostgresException("x", "FATAL", "FATAL", "57P01"), TestContext.Current.CancellationToken);

        Assert.True(handled);
        Assert.Equal(503, http.Response.StatusCode);
        Assert.Equal("1", http.Response.Headers.RetryAfter.ToString());
    }

    [Fact]
    public async Task A_read_that_meets_503_is_asked_once_more()
    {
        var replies = new Queue<HttpStatusCode>([HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK]);
        var http = new PlatHttp(new HttpClient(new Scripted(replies)) { BaseAddress = new("http://x/") });

        var seen = await http.Get("/api/thing", PlatformJson.Default.Done, TestContext.Current.CancellationToken);

        Assert.True(seen.Ok);
        Assert.Empty(replies);
    }

    [Fact]
    public async Task A_read_is_asked_at_most_twice()
    {
        var replies = new Queue<HttpStatusCode>([HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK]);
        var http = new PlatHttp(new HttpClient(new Scripted(replies)) { BaseAddress = new("http://x/") });

        var seen = await http.Get("/api/thing", PlatformJson.Default.Done, TestContext.Current.CancellationToken);

        Assert.False(seen.Ok);
        Assert.Single(replies);
    }

    sealed class Scripted(Queue<HttpStatusCode> replies) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(replies.Dequeue()) { Content = new StringContent("{}") });
    }
}
