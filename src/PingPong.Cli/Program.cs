using ConsoleAppFramework;
using PingPong.Cli;
using PingPong.Cli.Commands.Ops;
using PingPong.Cli.Commands.Players;

// Every command is an HTTP client of the API. Base URL: PINGPONG_API_URL (default http://localhost:5103).
ConsoleApp.ServiceProvider = new CliServices(CliSettings.FromEnvironment());

var app = ConsoleApp.Create();
app.UseFilter<ApiErrorFilter>();
app.Add<PlayerCommands>("players");
app.Add<OpsCommands>("ops");
await app.RunAsync(args);
