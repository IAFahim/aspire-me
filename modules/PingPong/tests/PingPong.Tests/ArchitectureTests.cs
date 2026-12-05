using System.Reflection;
using PingPong.Core;
using PingPong.Grains;

namespace PingPong.Tests;

public sealed class ArchitectureTests
{
    static readonly Assembly Core = typeof(Game).Assembly;
    static readonly Assembly Grains = typeof(IPlayerGrain).Assembly;
    static readonly Assembly Mcp = typeof(PingPong.Mcp.PingPongTools).Assembly;
    static readonly Assembly Cli = typeof(Platform.Cli.PlatHttp).Assembly;

    [Fact]
    public void Core_needs_only_the_base_library_and_the_platform_core() =>
        Assert.Equal(["Platform.Core"], Direct(Core));

    [Fact]
    public void Grains_hold_no_door_and_the_doors_hold_no_grain()
    {
        Assert.DoesNotContain(Reachable(Grains), n => n.StartsWith("ModelContextProtocol", StringComparison.Ordinal) || n is "Platform.Modules" or "PingPong.Mcp" or "Microsoft.AspNetCore.Http.Abstractions");
        Assert.DoesNotContain(Reachable(Mcp), n => n.StartsWith("Orleans", StringComparison.Ordinal) || n.StartsWith("Microsoft.Orleans", StringComparison.Ordinal) || n == "PingPong.Grains");
    }

    [Fact]
    public void Cli_runs_the_whole_game_without_a_host()
    {
        var reachable = Reachable(Cli);
        Assert.Contains("PingPong.Core", reachable);
        Assert.DoesNotContain(reachable, n => n is "PingPong.Grains" or "PingPong.Module" or "Platform.Host" || n.StartsWith("Microsoft.Orleans", StringComparison.Ordinal) || n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Stored_grain_state_uses_only_base_types()
    {
        var states = Grains.GetTypes().Where(t => t.Name.EndsWith("State", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(states);
        Assert.All(states.SelectMany(t => t.GetProperties()), p => Assert.Equal(typeof(object).Assembly, p.PropertyType.Assembly));
    }

    [Fact]
    public void Grain_names_on_the_wire_are_frozen()
    {
        Assert.Equal("PingPong.IPlayerGrain", typeof(IPlayerGrain).GetCustomAttribute<AliasAttribute>()!.Alias);
        Assert.Equal("PingPong.ILeaderboardGrain", typeof(ILeaderboardGrain).GetCustomAttribute<AliasAttribute>()!.Alias);
        Assert.Equal("player", GrainTypeOf(typeof(PlayerGrain)));
        Assert.Equal("leaderboard", GrainTypeOf(typeof(LeaderboardGrain)));
    }

    static string GrainTypeOf(Type grain) =>
        (string)grain.GetCustomAttributesData().Single(a => a.AttributeType == typeof(GrainTypeAttribute)).ConstructorArguments[0].Value!;

    static bool IsBase(string name) => name is "netstandard" or "mscorlib" or "System" || name.StartsWith("System.", StringComparison.Ordinal);

    static List<string> Direct(Assembly assembly) =>
        [.. assembly.GetReferencedAssemblies().Select(a => a.Name!).Where(n => !IsBase(n)).Order(StringComparer.Ordinal)];

    static HashSet<string> Reachable(Assembly root)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<Assembly>([root]);
        while (queue.TryDequeue(out var assembly))
        {
            foreach (var name in assembly.GetReferencedAssemblies().Select(a => a.Name!).Where(n => !IsBase(n) && seen.Add(n)))
            {
                Load(name, queue);
            }
        }

        return seen;
    }

    static void Load(string name, Queue<Assembly> queue)
    {
        try
        {
            queue.Enqueue(Assembly.Load(name));
        }
        catch (FileNotFoundException)
        {
        }
    }
}
