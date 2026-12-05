using ConsoleAppFramework;
using Platform.Cli;
using Platform.Cli.Commands;

ConsoleApp.ServiceProvider = new CliServices(Environment.GetEnvironmentVariable("PLAT_API_URL") ?? "http://localhost:5200");

var app = ConsoleApp.Create();
app.Add<ShopCommands>("shop");
app.Add<OfficeCommands>("office");
await app.RunAsync(args);
