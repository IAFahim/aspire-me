using System.Net.Http.Json;
using Aspire.Hosting.ApplicationModel;

// Dev and publish tool only. Never runs in production: deploy from committed Compose files instead.
var builder = DistributedApplication.CreateBuilder(args);

// `aspire publish -o deploy/compose` writes Docker Compose files from this model. Read them, strip
// secrets, commit them, deploy from them. The dashboard is left out: it shows env vars and secrets.
builder.AddDockerComposeEnvironment("compose").WithDashboard(false);

var adminKey = builder.AddParameter("admin-key", secret: true);

var postgres = builder.AddPostgres("postgres")
    .WithDataVolume("pingpong-postgres-data")
    .WithLifetime(ContainerLifetime.Persistent)
    .PublishAsDockerComposeService((_, service) =>
    {
        // In run mode Aspire creates the database itself; in Compose nothing would, so let the image do it.
        service.Environment["POSTGRES_DB"] = "pingpong";
        service.Restart = "unless-stopped";
        service.Healthcheck = new()
        {
            Test = ["CMD-SHELL", "pg_isready -U postgres -d pingpong"],
            Interval = "5s",
            Timeout = "5s",
            Retries = 12,
            StartPeriod = "5s",
        };
    });
var db = postgres.AddDatabase("pingpong-db", databaseName: "pingpong");

// One-shot: applies db/migrations/*.sql, then exits. The host waits for it to finish successfully.
var migrate = builder.AddDotnetProject("migrate", "../PingPong.Migrate/PingPong.Migrate.csproj")
    .WithReference(db)
    .WaitFor(db)
    .PublishAsDockerComposeService((_, service) => service.DependsOn["postgres"].Condition = "service_healthy");

var host = builder.AddDotnetProject("host", "../PingPong.Host/PingPong.Host.csproj")
    .WithReference(db)
    .WaitForCompletion(migrate)
    .WithEnvironment("PingPong__AdminKey", adminKey)
    .WithHttpHealthCheck("/health")
    .WithExternalHttpEndpoints()
    .PublishAsDockerComposeService((_, service) =>
    {
        // Loopback only: a TLS reverse proxy on the same machine is the public entry point.
        service.Ports = ["127.0.0.1:${HOST_PORT}:${HOST_PORT}"];
        service.Restart = "unless-stopped";
    });

// Dev chores as dashboard buttons (also `aspire resource host seed`). They only work against a running AppHost.
host.WithCommand("seed", "Seed players", async context =>
{
    using var http = await CreateClientAsync(host, context.CancellationToken);
    string[] players = ["alice", "bob", "carol"];
    for (var i = 0; i < players.Length; i++)
    {
        using var response = await http.PostAsJsonAsync($"/players/{players[i]}/rally", new { hits = (i + 1) * 5 }, context.CancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return CommandResults.Failure($"Seeding {players[i]} failed: {(int)response.StatusCode}");
        }
    }

    return CommandResults.Success("Seeded alice, bob and carol.");
});

host.WithCommand("reset", "Reset all players", async context =>
{
    using var http = await CreateClientAsync(host, context.CancellationToken);
    using var request = new HttpRequestMessage(HttpMethod.Post, "/ops/reset-all");
    request.Headers.Add("X-Admin-Key", await adminKey.Resource.GetValueAsync(context.CancellationToken));
    using var response = await http.SendAsync(request, context.CancellationToken);
    return response.IsSuccessStatusCode
        ? CommandResults.Success(await response.Content.ReadAsStringAsync(context.CancellationToken))
        : CommandResults.Failure($"Reset failed: {(int)response.StatusCode}");
});

builder.Build().Run();

static Task<HttpClient> CreateClientAsync(IResourceBuilder<IResourceWithEndpoints> resource, CancellationToken cancellationToken)
{
    var endpoint = resource.GetEndpoint("http");
    return Task.FromResult(new HttpClient { BaseAddress = new Uri(endpoint.Url) });
}
