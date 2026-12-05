using System.Collections.Immutable;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using Directory.Core;

BenchmarkSwitcher.FromAssembly(typeof(ReachBench).Assembly).Run(args);

[MemoryDiagnoser]
public class ReachBench
{
    Edge[] edges = [];
    Guid user;

    [Params(10, 1000, 10_000)]
    public int Groups { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(42);
        var ids = Enumerable.Range(0, Groups).Select(_ => Guid.CreateVersion7()).ToArray();
        var nested = Enumerable.Range(1, Groups - 1).Select(i => new Edge(ids[i], ids[random.Next(i)], "g" + i));
        user = Guid.CreateVersion7();
        var direct = Enumerable.Range(0, 3).Select(_ => ids[random.Next(Groups)]).Distinct().Select(g => new Edge(user, g, "direct"));
        edges = [.. nested, .. direct];
    }

    [Benchmark]
    public int EffectiveGroups() => Membership.Reach(edges, user).Count;
}

[MemoryDiagnoser]
public class FilterBench
{
    ImmutableArray<Entry> entries = [];
    Filter filter = null!;

    [Params(100, 10_000)]
    public int Entries { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var snapshot = Enumerable.Range(0, Entries).Select(i => new Entry("CN=u" + i + ",OU=corp,DC=plat,DC=local",
        [
            new("objectClass", ["top", "person", "user"]), new("cn", ["u" + i]), new("mail", i % 3 == 0 ? [] : ["u" + i + "@plat.local"]),
            new("memberOf", i % 2 == 0 ? ["CN=staff,OU=corp,DC=plat,DC=local"] : []),
        ]));
        entries = [.. snapshot];
        filter = new AndFilter([new EqualFilter("objectClass", "user"), new PresentFilter("memberOf"), new SubstringFilter("mail", "u", [], "@plat.local")]);
    }

    [Benchmark]
    public int Matches() => entries.Count(filter.Matches);
}
