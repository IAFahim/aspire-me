using PingPong.Host;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
var hosting = builder.AddPingPongSilo();
builder.Services.AddProblemDetails();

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
