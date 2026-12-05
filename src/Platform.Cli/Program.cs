using ConsoleAppFramework;
using Directory.Cli;
using Office.Cli;
using PingPong.Cli;
using Platform.Cli;

var services = CliServices.Create(CliSettings.FromEnvironment())
    .Module<PingPongCli>()
    .Module<DirectoryCli>()
    .Module<OfficeCli>();

ConsoleApp.ServiceProvider = services;
ConsoleApp.LogError = message => Console.Error.WriteLine(message);

var app = ConsoleApp.Create();
app.UseFilter<NetworkErrorFilter>();
app.Add<PlatformCommands>();
await app.RunAsync(args);
