using ConsoleAppFramework;
using Directory.Cli;
using Office.Cli;
using PingPong.Cli;
using Platform.Cli;
using Telesales.Cli;

var services = CliServices.Create(CliSettings.FromEnvironment())
    .Module<PingPongCli>()
    .Module<DirectoryCli>()
    .Module<OfficeCli>()
    .Module<TelesalesCli>();

ConsoleApp.ServiceProvider = services;
ConsoleApp.LogError = message => Console.Error.WriteLine(message);

var app = ConsoleApp.Create();
app.UseFilter<NetworkErrorFilter>();
app.Add<PlatformCommands>();
await app.RunAsync(args);
