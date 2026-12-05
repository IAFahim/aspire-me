using System.Reflection;
using Office.Core;

namespace Office.Tests;

public sealed class ArchitectureTests
{
    static readonly Assembly Core = typeof(Staff).Assembly;
    static readonly Assembly Store = typeof(Office.Postgres.OfficeStore).Assembly;
    static readonly Assembly Mcp = typeof(Office.Mcp.OfficeTools).Assembly;
    static readonly Assembly Cli = typeof(Platform.Cli.PlatHttp).Assembly;

    [Fact]
    public void Core_needs_only_the_base_library_and_the_platform_core() =>
        Assert.Equal(["Platform.Core"], Direct(Core));

    [Fact]
    public void The_store_holds_no_door_and_the_doors_hold_no_store()
    {
        Assert.DoesNotContain(Reachable(Store), n => n.StartsWith("ModelContextProtocol", StringComparison.Ordinal) || n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) || n is "Platform.Modules" or "Office.Mcp");
        Assert.DoesNotContain(Reachable(Mcp), n => n is "Npgsql" or "Office.Postgres" or "Platform.Sql");
    }

    [Fact]
    public void Cli_runs_the_whole_office_against_postgres_without_a_host()
    {
        var reachable = Reachable(Cli);
        Assert.Contains("Office.Core", reachable);
        Assert.Contains("Office.Postgres", reachable);
        Assert.DoesNotContain(reachable, n => n is "Office.Module" or "Platform.Host" || n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void The_module_declares_its_two_roles() =>
        Assert.Equal(["office.approver", "office.admin"], Office.Module.OfficeModule.Roles.Select(r => r.Name));

    [Fact]
    public void Migrate_carries_the_office_migrations()
    {
        var office = Platform.Migrate.MigrationSet.Load().Single(d => d.Database == "office");
        Assert.Equal(["0001_people_leave_assets.sql", "0002_nothing_is_deleted.sql"], office.Files.Select(f => f.Name));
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
