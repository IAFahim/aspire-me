using ConsoleAppFramework;
using PingPong.Cli;
using Telesales.Cli;
using Platform.Cli;

var services = CliServices.Create(CliSettings.FromEnvironment())
    .Module<PingPongCli>()
    .Module<TelesalesCli>();

ConsoleApp.ServiceProvider = services;
ConsoleApp.LogError = message => Console.Error.WriteLine(message);

var app = ConsoleApp.Create();
app.UseFilter<NetworkErrorFilter>();
app.Add<PlatformCommands>();
await app.RunAsync(args);
