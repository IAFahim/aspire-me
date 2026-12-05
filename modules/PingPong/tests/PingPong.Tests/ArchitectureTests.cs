using System.Reflection;
using PingPong.Contracts;
using PingPong.Domain;

namespace PingPong.Tests;

/// <summary>
/// PingPong's own dependency rules (the platform-wide ones are in tests/Platform.Tests), checked over the compiled assemblies
/// (including transitive references), not over .csproj files.
/// </summary>
public sealed class ArchitectureTests
{
    private static readonly Assembly Contracts = typeof(PingRequest).Assembly;
    private static readonly Assembly Domain = typeof(IPlayerGrain).Assembly;
    private static readonly Assembly Cli = typeof(Platform.Cli.PlatApi).Assembly;

    [Fact]
    public void Contracts_references_only_the_base_library()
    {
        var offenders = Contracts.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(name => !IsFramework(name))
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Cli_reaches_ping_pong_through_its_contracts_only()
    {
        var references = TransitiveReferences(Cli);
        Assert.DoesNotContain(references, name => name.StartsWith("Orleans", StringComparison.Ordinal));
        Assert.DoesNotContain("PingPong.Domain", references);
        Assert.DoesNotContain("PingPong.Module", references);
        Assert.Contains("PingPong.Contracts", references);
    }

    [Fact]
    public void Domain_never_references_Contracts()
    {
        Assert.DoesNotContain("PingPong.Contracts", TransitiveReferences(Domain));
        Assert.Contains(TransitiveReferences(Domain), name => name.StartsWith("Orleans", StringComparison.Ordinal));
    }

    [Fact]
    public void Stored_grain_state_uses_no_Contracts_types()
    {
        var stateTypes = Domain.GetTypes().Where(t => t.Name.EndsWith("State", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(stateTypes);
        foreach (var type in stateTypes)
        {
            foreach (var property in type.GetProperties())
            {
                Assert.NotEqual(Contracts, property.PropertyType.Assembly);
            }
        }
    }

    private static bool IsFramework(string name) =>
        name is "netstandard" or "mscorlib" or "System" || name.StartsWith("System.", StringComparison.Ordinal);

    /// <summary>Every non-framework assembly reachable from <paramref name="root"/>.</summary>
    private static HashSet<string> TransitiveReferences(Assembly root)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<Assembly>([root]);
        while (queue.TryDequeue(out var assembly))
        {
            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                if (IsFramework(reference.Name!) || reference.Name!.StartsWith("Microsoft.", StringComparison.Ordinal) && !reference.Name.StartsWith("Microsoft.Orleans", StringComparison.Ordinal))
                {
                    continue;
                }

                if (seen.Add(reference.Name!))
                {
                    try
                    {
                        queue.Enqueue(Assembly.Load(reference));
                    }
                    catch (FileNotFoundException)
                    {
                        // Not deployed next to the tests; the name is still recorded.
                    }
                }
            }
        }

        return seen;
    }
}
