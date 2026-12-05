using System.Reflection;
using Telesales.Core;

namespace Telesales.Tests;

public sealed class ArchitectureTests
{
    static readonly Assembly Core = typeof(Sales).Assembly;
    static readonly Assembly Store = typeof(Telesales.Postgres.TelesalesStore).Assembly;
    static readonly Assembly Mcp = typeof(Telesales.Mcp.TelesalesTools).Assembly;
    static readonly Assembly Cli = typeof(Platform.Cli.PlatHttp).Assembly;

    [Fact]
    public void Core_needs_only_the_base_library_and_the_platform_core() =>
        Assert.Equal(["Platform.Core"], Direct(Core));

    [Fact]
    public void The_store_holds_no_door_and_the_tools_hold_no_database()
    {
        Assert.DoesNotContain(Reachable(Store), n => n.StartsWith("ModelContextProtocol", StringComparison.Ordinal) || n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) || n is "Platform.Modules" or "Platform.Data");
        Assert.DoesNotContain(Reachable(Mcp), n => n is "Npgsql" or "Telesales.Postgres" or "Platform.Sql");
    }

    [Fact]
    public void Cli_runs_telesales_without_a_host()
    {
        var reachable = Reachable(Cli);
        Assert.Contains("Telesales.Postgres", reachable);
        Assert.DoesNotContain(reachable, n => n is "Telesales.Module" or "Platform.Host" or "Platform.Data" || n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Core_types_hold_no_mutable_state()
    {
        var types = Core.GetTypes().Where(t => !t.Name.StartsWith('<')).ToList();
        var statics = types.SelectMany(t => t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(f => !f.IsInitOnly && !f.IsLiteral && !f.Name.StartsWith('<') && !typeof(System.Text.Json.Serialization.JsonSerializerContext).IsAssignableFrom(t))
            .Select(f => t.Name + "." + f.Name));
        var records = types.Where(t => t.GetMethod("<Clone>$") is not null || t.IsValueType && !t.IsEnum)
            .SelectMany(t => t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(f => !f.IsInitOnly)
            .Select(f => t.Name + "." + f.Name));
        var mutable = statics.Concat(records).ToList();
        Assert.True(mutable.Count == 0, string.Join(", ", mutable));
    }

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
                try
                {
                    queue.Enqueue(Assembly.Load(name));
                }
                catch (FileNotFoundException)
                {
                }
            }
        }

        return seen;
    }
}
