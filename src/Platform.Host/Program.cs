using Directory.Module;
using Office.Module;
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
builder.AddModule<OfficeModule, WebApplicationBuilder>();

var app = builder.Build();
ModuleHostExtensions.CheckSelection(app.Configuration, app.Services.GetServices<KnownModule>().Select(m => m.Name));

app.UseExceptionHandler();
app.UseSecurityHeaders();
app.UseStaticFiles();
app.UseRouting();
app.UseMcpOriginGuard();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapDefaultEndpoints();

var api = app.MapPlatformApi();
api.MapModule<PingPongModule>();
api.MapModule<DirectoryModule>();
api.MapModule<OfficeModule>();

app.MapPlatformMcp();
app.MapWebApp();
app.Run();

public partial class Program;
