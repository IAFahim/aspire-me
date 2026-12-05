using PingPong.Contracts;
using PingPong.Host;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
var hosting = builder.AddPingPongSilo();
builder.Services.AddProblemDetails();
// Source-generated JSON for every DTO, the same metadata the AOT CLI uses. Keeps the API reflection-free, so
// splitting a module out into its own Native AOT process later is a move, not a rewrite.
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, ContractsJson.Default));

var app = builder.Build();

app.Logger.LogInformation(
    "PingPong host starting: clustering={Clustering}, storage={Storage}, environment={Environment}",
    hosting.Clustering, hosting.Storage, app.Environment.EnvironmentName);

app.UseExceptionHandler();
app.MapDefaultEndpoints();
app.MapPlayerEndpoints();
app.MapOpsEndpoints();
app.MapGet("/", () => TypedResults.Text("pingpong: POST /players/{player}/ping\n"));

app.Run();

/// <summary>Entry point marker, so tests can start the real host with WebApplicationFactory.</summary>
public partial class Program;
