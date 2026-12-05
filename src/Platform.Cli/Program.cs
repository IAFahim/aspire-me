using ConsoleAppFramework;
using Platform.Cli;

// Every command is an HTTP client of the platform API: PLAT_URL (default http://localhost:5100), PLAT_KEY.
// Module commands register themselves with [RegisterCommands("<module> <noun>")] in modules/<X>/cli/.
ConsoleApp.ServiceProvider = new CliServices(CliSettings.FromEnvironment());
// Errors go to stderr, so `plat ... --json | jq` never sees them (the default writes to stdout).
ConsoleApp.LogError = message => Console.Error.WriteLine(message);

var app = ConsoleApp.Create();
app.UseFilter<ApiErrorFilter>();
app.Add<PlatformCommands>();
await app.RunAsync(args);
