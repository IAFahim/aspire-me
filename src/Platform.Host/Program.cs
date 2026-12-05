using PingPong.Module;
using Platform.Host;
using Platform.Modules;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
// A module whose dependency is switched off (Platform:Modules) fails here at startup, not on its first request.
builder.Host.UseDefaultServiceProvider(o => { o.ValidateOnBuild = true; o.ValidateScopes = true; });
builder.Services.AddProblemDetails();
builder.AddPlatformSignIn();

// Adding a module: one line here and one line below.
builder.AddModule<PingPongModule, WebApplicationBuilder>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseSecurityHeaders();
app.UseRateLimiter();
app.MapDefaultEndpoints();

var api = app.MapPlatformApi();
api.MapModule<PingPongModule>();

app.MapWebApp();
app.Run();

/// <summary>Entry point marker, so tests can start the real host with WebApplicationFactory.</summary>
public partial class Program;
