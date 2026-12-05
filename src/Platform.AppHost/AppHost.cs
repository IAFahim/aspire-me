using System.Net.Http.Headers;
using System.Net.Http.Json;
using Aspire.Hosting.ApplicationModel;

var builder = DistributedApplication.CreateBuilder(args);

builder.AddDockerComposeEnvironment("compose").WithDashboard(false);

var apiKey = builder.AddParameter("platform-api-key",
    new GenerateParameterDefault { MinLength = 32, Special = false }, secret: true, persist: true);
var dbSecret = builder.AddParameter("platform-db-secret",
    new GenerateParameterDefault { MinLength = 32, Special = false }, secret: true, persist: true);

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
        service.Ports = ["127.0.0.1:${HOST_PORT}:${HOST_PORT}"];
        service.Restart = "unless-stopped";
    });

if (builder.ExecutionContext.IsRunMode)
{
    builder.AddViteApp("web", "../Platform.Web")
        .WithReference(host)
        .WaitFor(host)
        .WithExternalHttpEndpoints();
}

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
