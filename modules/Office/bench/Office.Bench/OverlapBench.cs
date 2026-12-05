using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using Office.Core;

BenchmarkSwitcher.FromAssembly(typeof(OverlapBench).Assembly).Run(args);

[MemoryDiagnoser]
public class OverlapBench
{
    const int WeekStart = 740_000;

    int[] from = [];
    int[] to = [];
    int[] hits = [];

    [Params(10, 1000, 100_000)]
    public int Intervals { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(42);
        from = [.. Enumerable.Range(0, Intervals).Select(_ => WeekStart + random.Next(-200, 200))];
        to = [.. from.Select(f => f + random.Next(0, 15))];
        hits = new int[Intervals];
    }

    [Benchmark(Baseline = true)]
    public int Scalar() => Overlap.Scalar(from, to, WeekStart, hits);

    [Benchmark]
    public int Vectorized() => Overlap.Vectorized(from, to, WeekStart, hits);
}
