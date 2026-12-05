using System.Collections.Immutable;
using BenchmarkDotNet.Attributes;
using Telesales.Core;

namespace Telesales.Bench;

[MemoryDiagnoser]
public class SumsBench
{
    const int Agents = 8;

    CallSet set = null!;

    [Params(100, 10_000, 1_000_000)]
    public int Calls { get; set; }

    [GlobalSetup]
    public void Setup() => set = Make(Calls, new Random(20261205));

    [Benchmark(Baseline = true)]
    public Sums Scalar() => ScalarSums.Of(set);

    [Benchmark]
    public Sums Simd() => SimdSums.Of(set);

    static CallSet Make(int count, Random random)
    {
        var outcomes = new byte[count];
        var hours = new byte[count];
        var seconds = new int[count];
        for (var i = 0; i < count; i++)
        {
            outcomes[i] = (byte)random.Next(5);
            hours[i] = (byte)random.Next(CallSet.HoursPerDay);
            seconds[i] = random.Next(0, 1800);
        }

        var starts = Enumerable.Range(0, Agents + 1).Select(a => (int)((long)count * a / Agents));
        var names = Enumerable.Range(0, Agents).Select(a => "agent" + a);
        return new CallSet([.. names], [.. starts], [.. outcomes], [.. hours], [.. seconds]);
    }
}
