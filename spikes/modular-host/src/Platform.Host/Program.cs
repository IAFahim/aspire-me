using Office.Module;
using Platform.Modules;
using Shop.Module;

var builder = WebApplication.CreateSlimBuilder(args);

// Fail at startup, not at the first request, if a module's dependency (e.g. Office -> IShopCatalog) is switched off.
builder.Host.UseDefaultServiceProvider(o => { o.ValidateOnBuild = true; o.ValidateScopes = true; });

// Under Native AOT the slim builder has no reflection JSON fallback: without this, TypedResults.ValidationProblem
// throws NotSupportedException at run time even though the publish had zero warnings (found by scripts/smoke.sh).
builder.Services.AddProblemDetails();

// Adding service N+1 is one line here and one line below. Explicit generic calls: no scanning, AOT safe.
builder
    .AddModule<ShopModule, WebApplicationBuilder>()
    .AddModule<OfficeModule, WebApplicationBuilder>();

var app = builder.Build();

app.MapModule<ShopModule>()
   .MapModule<OfficeModule>();
app.MapGet("/health", () => "ok");

app.Run();
