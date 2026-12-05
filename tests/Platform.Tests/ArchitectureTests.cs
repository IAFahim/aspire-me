using System.Reflection;

namespace Platform.Tests;

/// <summary>
/// The platform's dependency rules (docs/services/PLAN.md sections 2 and 3), checked over compiled assemblies including
/// transitive references, not over .csproj files.
/// </summary>
public sealed class ArchitectureTests
{
    private static readonly Assembly Kernel = typeof(Platform.Modules.IModule).Assembly;
    private static readonly Assembly Cli = typeof(Platform.Cli.PlatApi).Assembly;
    private static readonly Assembly Host = typeof(Program).Assembly;

    /// <summary>Every module the host composes, found through its references (the host names each one explicitly).</summary>
    private static IReadOnlyList<Assembly> ModuleAssemblies() =>
        Host.GetReferencedAssemblies().Where(a => a.Name!.EndsWith(".Module", StringComparison.Ordinal)).Select(Assembly.Load).ToList();

    [Fact]
    public void Kernel_needs_nothing_beyond_aspnet()
    {
        var offenders = Kernel.GetReferencedAssemblies().Select(a => a.Name!).Where(n => !IsFramework(n) && !n.StartsWith("Microsoft.", StringComparison.Ordinal)).ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void Cli_talks_http_only()
    {
        var references = TransitiveReferences(Cli);
        Assert.DoesNotContain(references, n => n.StartsWith("Orleans", StringComparison.Ordinal) || n.StartsWith("Npgsql", StringComparison.Ordinal));
        Assert.DoesNotContain(references, n => n.EndsWith(".Module", StringComparison.Ordinal) || n.EndsWith(".Domain", StringComparison.Ordinal));
        Assert.DoesNotContain("Platform.Host", references);
        Assert.All(references.Where(n => !n.StartsWith("Microsoft.", StringComparison.Ordinal)),
            n => Assert.True(n.EndsWith(".Contracts", StringComparison.Ordinal) || n == "ConsoleAppFramework", $"CLI references {n}"));
    }

    [Fact]
    public void The_host_composes_at_least_ping_pong() =>
        Assert.Contains(ModuleAssemblies(), a => a.GetName().Name == "PingPong.Module");

    [Fact]
    public void No_module_references_another_module()
    {
        var modules = ModuleAssemblies().Select(a => a.GetName().Name!.Split('.')[0]).ToHashSet();
        foreach (var module in ModuleAssemblies())
        {
            var own = module.GetName().Name!.Split('.')[0];
            var foreign = TransitiveReferences(module).Where(n => modules.Contains(n.Split('.')[0]) && n.Split('.')[0] != own).ToList();
            Assert.True(foreign.Count == 0, $"{module.GetName().Name} references {string.Join(", ", foreign)}");
        }
    }

    [Fact]
    public void Module_internals_stay_internal()
    {
        foreach (var module in ModuleAssemblies())
        {
            var exported = module.GetExportedTypes().Where(t => !typeof(Platform.Modules.IModule).IsAssignableFrom(t)).Select(t => t.FullName).ToList();
            Assert.True(exported.Count == 0, $"{module.GetName().Name} exports {string.Join(", ", exported)}; only its IModule may be public");
        }
    }

    private static bool IsFramework(string name) =>
        name is "netstandard" or "mscorlib" or "System" || name.StartsWith("System.", StringComparison.Ordinal);

    private static HashSet<string> TransitiveReferences(Assembly root)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<Assembly>([root]);
        while (queue.TryDequeue(out var assembly))
        {
            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                var name = reference.Name!;
                if (IsFramework(name) || name.StartsWith("Microsoft.", StringComparison.Ordinal) && !name.StartsWith("Microsoft.Orleans", StringComparison.Ordinal))
                {
                    continue;
                }

                if (seen.Add(name))
                {
                    try
                    {
                        queue.Enqueue(Assembly.Load(reference));
                    }
                    catch (FileNotFoundException)
                    {
                    }
                }
            }
        }

        return seen;
    }
}
