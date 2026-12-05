using Directory.Module;
using PingPong.Module;
using Platform.Host;
using Platform.Modules;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Host.UseDefaultServiceProvider(o => { o.ValidateOnBuild = true; o.ValidateScopes = true; });
builder.Services.AddProblemDetails();
builder.AddPlatformApi();
builder.AddPlatformMcp();

builder.AddModule<PingPongModule, WebApplicationBuilder>();
builder.AddModule<DirectoryModule, WebApplicationBuilder>();

var app = builder.Build();
ModuleHostExtensions.CheckSelection(app.Configuration, app.Services.GetServices<KnownModule>().Select(m => m.Name));

app.UseExceptionHandler();
app.UseSecurityHeaders();
app.UseStaticFiles();
// Routing after static files: the web app's "{**path}" fallback would otherwise match every file first, and files would never be served.
app.UseRouting();
app.UseMcpOriginGuard();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapDefaultEndpoints();

var api = app.MapPlatformApi();
api.MapModule<PingPongModule>();
api.MapModule<DirectoryModule>();

app.MapPlatformMcp();
app.MapWebApp();
app.Run();

public partial class Program;
