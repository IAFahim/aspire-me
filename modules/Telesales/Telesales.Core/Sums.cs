using System;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Telesales.Core;

public sealed record CallSet(
    ImmutableArray<string> Agents,
    ImmutableArray<int> Starts,
    ImmutableArray<byte> Outcomes,
    ImmutableArray<byte> Hours,
    ImmutableArray<int> Seconds)
{
    public const int HoursPerDay = 24;

    public int Count => Outcomes.Length;

    public int From(int agent) => Starts[agent];

    public int Length(int agent) => Starts[agent + 1] - Starts[agent];
}

public readonly record struct Tally(long Calls, long Connects, long Wins, long Seconds)
{
    public static Tally operator +(Tally a, Tally b) => new(a.Calls + b.Calls, a.Connects + b.Connects, a.Wins + b.Wins, a.Seconds + b.Seconds);
}

public sealed record Sums(Tally Total, ImmutableArray<Tally> Agents, ImmutableArray<long> Hours);

public static class ScalarSums
{
    public static Sums Of(CallSet set) =>
        new(Tally(set, 0, set.Count), [.. Enumerable.Range(0, set.Agents.Length).Select(a => Tally(set, set.From(a), set.Length(a)))], Hours(set.Hours.AsSpan()));

    public static Tally Tally(CallSet set, int from, int length)
    {
        var outcomes = set.Outcomes.AsSpan(from, length);
        var seconds = set.Seconds.AsSpan(from, length);
        long connects = 0, wins = 0, talk = 0;
        for (var i = 0; i < outcomes.Length; i++)
        {
            connects += outcomes[i] != (byte)Outcome.NoAnswer ? 1 : 0;
            wins += outcomes[i] == (byte)Outcome.Won ? 1 : 0;
            talk += seconds[i];
        }

        return new(length, connects, wins, talk);
    }

    public static ImmutableArray<long> Hours(ReadOnlySpan<byte> hours)
    {
        var counts = new long[CallSet.HoursPerDay];
        foreach (var hour in hours)
        {
            counts[hour]++;
        }

        return ImmutableCollectionsMarshal.AsImmutableArray(counts);
    }
}

public static class SimdSums
{
    public static Sums Of(CallSet set) =>
        new(Tally(set, 0, set.Count), [.. Enumerable.Range(0, set.Agents.Length).Select(a => Tally(set, set.From(a), set.Length(a)))], Hours(set.Hours.AsSpan()));

    public static Tally Tally(CallSet set, int from, int length)
    {
        var outcomes = set.Outcomes.AsSpan(from, length);
        return new(length, length - Count(outcomes, (byte)Outcome.NoAnswer), Count(outcomes, (byte)Outcome.Won), Sum(set.Seconds.AsSpan(from, length)));
    }

    public static ImmutableArray<long> Hours(ReadOnlySpan<byte> hours)
    {
        var counts = new long[CallSet.HoursPerDay];
        for (var hour = 0; hour < counts.Length; hour++)
        {
            counts[hour] = Count(hours, (byte)hour);
        }

        return ImmutableCollectionsMarshal.AsImmutableArray(counts);
    }

    public static long Count(ReadOnlySpan<byte> values, byte target)
    {
        var total = 0L;
        for (var i = 0; i < values.Length; i += Block)
        {
            total += CountBlock(values.Slice(i, Math.Min(Block, values.Length - i)), target);
        }

        return total;
    }

    public static long Sum(ReadOnlySpan<int> values)
    {
        var sums = Vector<long>.Zero;
        var i = 0;
        for (; i <= values.Length - Vector<int>.Count; i += Vector<int>.Count)
        {
            Vector.Widen(new Vector<int>(values[i..]), out var low, out var high);
            sums += low + high;
        }

        return Vector.Sum(sums) + TailSum(values[i..]);
    }

    static int Block => Vector<byte>.Count * byte.MaxValue;

    static long CountBlock(ReadOnlySpan<byte> block, byte target)
    {
        var counts = Vector<byte>.Zero;
        var match = new Vector<byte>(target);
        var i = 0;
        for (; i <= block.Length - Vector<byte>.Count; i += Vector<byte>.Count)
        {
            counts -= Vector.Equals(new Vector<byte>(block[i..]), match);
        }

        return Widened(counts) + TailCount(block[i..], target);
    }

    static long Widened(Vector<byte> counts)
    {
        Vector.Widen(counts, out var low, out var high);
        return Vector.Sum(low + high);
    }

    static long TailCount(ReadOnlySpan<byte> rest, byte target)
    {
        var count = 0L;
        foreach (var value in rest)
        {
            count += value == target ? 1 : 0;
        }

        return count;
    }

    static long TailSum(ReadOnlySpan<int> rest)
    {
        var sum = 0L;
        foreach (var value in rest)
        {
            sum += value;
        }

        return sum;
    }
}
