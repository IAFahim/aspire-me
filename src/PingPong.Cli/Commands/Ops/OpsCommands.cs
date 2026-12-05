using PingPong.Cli.Api;

namespace PingPong.Cli.Commands.Ops;

/// <summary>Admin commands. They need PINGPONG_ADMIN_KEY to match the host's PingPong:AdminKey.</summary>
public sealed class OpsCommands(PingPongApiClient api)
{
    /// <summary>Show how the host is wired: environment, clustering, storage and silo.</summary>
    public async Task Info(CancellationToken cancellationToken = default)
    {
        var info = await api.ServerInfoAsync(cancellationToken);
        Console.WriteLine($"environment  {info.Environment}");
        Console.WriteLine($"clustering   {info.Clustering}");
        Console.WriteLine($"storage      {info.Storage}");
        Console.WriteLine($"cluster id   {info.ClusterId}");
        Console.WriteLine($"silo         {info.Silo}");
        Console.WriteLine($"version      {info.Version}");
    }

    /// <summary>Reset every player on the leaderboard.</summary>
    public async Task ResetAll(CancellationToken cancellationToken = default)
    {
        var result = await api.ResetAllAsync(cancellationToken);
        Console.WriteLine($"reset {result.PlayersReset} players.");
    }
}
