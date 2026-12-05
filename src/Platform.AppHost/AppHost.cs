using System.Net.Http.Headers;
using System.Net.Http.Json;
using Aspire.Hosting.ApplicationModel;

// Dev and publish tool only. Never runs in production: deploy from the committed Compose files instead.
//
//   postgres ──► migrate (admin login; creates every database and login, then exits)
//       │
//       └──────► host (each module as <module>_app, derived from platform-db-secret) ◄── web (Vite dev server, /api proxied)
var builder = DistributedApplication.CreateBuilder(args);

// `aspire publish -o deploy/compose` writes Docker Compose files from this model. The dashboard is left out: it
// shows environment variables, and with them secrets.
builder.AddDockerComposeEnvironment("compose").WithDashboard(false);

// Two generated secrets, kept in user secrets so they survive restarts. The API key is what `plat` (PLAT_KEY) and the
// sign-in page take; the database secret never leaves the AppHost, migrate and host.
var apiKey = builder.AddParameter("platform-api-key",
    new GenerateParameterDefault { MinLength = 32, Special = false }, secret: true, persist: true);
var dbSecret = builder.AddParameter("platform-db-secret",
    new GenerateParameterDefault { MinLength = 32, Special = false }, secret: true, persist: true);

// One server, one database per module (plus "platform" for Orleans clustering). Migrate creates the databases, so
// there is no AddDatabase here. max_connections: 4 per module pool x 5 databases, health checks, migrate, psql.
var postgres = builder.AddPostgres("postgres")
    .WithDataVolume("pingpong-postgres-data")
    .WithLifetime(ContainerLifetime.Persistent)
    .WithArgs("-c", "max_connections=40")
    .PublishAsDockerComposeService((_, service) =>
    {
        service.Restart = "unless-stopped";
        service.Healthcheck = new()
        {
            Test = ["CMD-SHELL", "pg_isready -U postgres -d postgres"],
            Interval = "5s",
            Timeout = "5s",
            Retries = 12,
            StartPeriod = "5s",
        };
    });

// The host gets the address only. Usernames and passwords are derived per module from platform-db-secret.
var endpoint = postgres.Resource.PrimaryEndpoint;
var server = builder.AddConnectionString("platform-server", ReferenceExpression.Create(
    $"Host={endpoint.Property(EndpointProperty.Host)};Port={endpoint.Property(EndpointProperty.Port)}"));

var migrate = builder.AddDotnetProject("migrate", "../Platform.Migrate/Platform.Migrate.csproj")
    .WithReference(postgres, connectionName: "platform-admin")
    .WithEnvironment("PLATFORM_DB_SECRET", dbSecret)
    .WaitFor(postgres)
    .PublishAsDockerComposeService((_, service) => service.DependsOn["postgres"].Condition = "service_healthy");

var host = builder.AddDotnetProject("host", "../Platform.Host/Platform.Host.csproj")
    .WithReference(server)
    .WithEnvironment("PLATFORM_DB_SECRET", dbSecret)
    .WithEnvironment("Platform__ApiKey", apiKey)
    .WaitForCompletion(migrate)
    .WithHttpHealthCheck("/health")
    .WithExternalHttpEndpoints()
    .PublishAsDockerComposeService((_, service) =>
    {
        // Loopback only: a TLS reverse proxy on the same machine is the public entry point.
        service.Ports = ["127.0.0.1:${HOST_PORT}:${HOST_PORT}"];
        service.Restart = "unless-stopped";
    });

// The web app in development: Vite with hot reload, /api proxied to the host. Published, the host serves the built
// app itself (npm run build writes into the host's wwwroot), so this resource is dev only.
if (builder.ExecutionContext.IsRunMode)
{
    builder.AddViteApp("web", "../Platform.Web")
        .WithReference(host)
        .WaitFor(host)
        .WithExternalHttpEndpoints();
}

// Dev chores as dashboard buttons (also `aspire resource host seed`). They only work against a running AppHost.
host.WithCommand("seed", "Seed demo data", async context =>
{
    using var http = await CreateClientAsync(context.CancellationToken);
    string[] players = ["alice", "bob", "carol"];
    for (var i = 0; i < players.Length; i++)
    {
        using var response = await http.PostAsJsonAsync($"/api/pingpong/players/{players[i]}/rally", new { hits = (i + 1) * 5 }, context.CancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return CommandResults.Failure($"Seeding {players[i]} failed: {(int)response.StatusCode}");
        }
    }

    return CommandResults.Success("Seeded ping pong players alice, bob and carol.");
});

host.WithCommand("reset", "Reset ping pong", async context =>
{
    using var http = await CreateClientAsync(context.CancellationToken);
    using var response = await http.PostAsync("/api/pingpong/ops/reset-all", content: null, context.CancellationToken);
    return response.IsSuccessStatusCode
        ? CommandResults.Success(await response.Content.ReadAsStringAsync(context.CancellationToken))
        : CommandResults.Failure($"Reset failed: {(int)response.StatusCode}");
});

builder.Build().Run();

async Task<HttpClient> CreateClientAsync(CancellationToken cancellationToken)
{
    var http = new HttpClient { BaseAddress = new Uri(host.GetEndpoint("http").Url) };
    http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await apiKey.Resource.GetValueAsync(cancellationToken));
    return http;
}
