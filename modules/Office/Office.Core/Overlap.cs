using System;
using System.Numerics;
using System.Runtime.Intrinsics;

namespace Office.Core;

public static class Overlap
{
    public const int Days = 7;

    public static bool Touches(int from, int to, int weekStart) => from < weekStart + Days && to >= weekStart;

    public static int Scalar(ReadOnlySpan<int> from, ReadOnlySpan<int> to, int weekStart, Span<int> hits) =>
        ScalarFrom(from, to, weekStart, hits, 0, 0);

    public static int Vectorized(ReadOnlySpan<int> from, ReadOnlySpan<int> to, int weekStart, Span<int> hits)
    {
        var whole = Vector256.IsHardwareAccelerated ? from.Length - from.Length % Vector256<int>.Count : 0;
        var count = 0;
        for (var i = 0; i < whole; i += Vector256<int>.Count)
        {
            count = Block(Vector256.Create(from[i..]), Vector256.Create(to[i..]), weekStart, i, hits, count);
        }

        return ScalarFrom(from, to, weekStart, hits, whole, count);
    }

    static int ScalarFrom(ReadOnlySpan<int> from, ReadOnlySpan<int> to, int weekStart, Span<int> hits, int start, int count)
    {
        for (var i = start; i < from.Length; i++)
        {
            hits[count] = i;
            count += Touches(from[i], to[i], weekStart) ? 1 : 0;
        }

        return count;
    }

    static int Block(Vector256<int> from, Vector256<int> to, int weekStart, int offset, Span<int> hits, int count)
    {
        var inside = Vector256.LessThan(from, Vector256.Create(weekStart + Days)) & Vector256.GreaterThanOrEqual(to, Vector256.Create(weekStart));
        return Emit(inside.ExtractMostSignificantBits(), offset, hits, count);
    }

    static int Emit(uint bits, int offset, Span<int> hits, int count)
    {
        for (; bits != 0; bits &= bits - 1)
        {
            hits[count++] = offset + BitOperations.TrailingZeroCount(bits);
        }

        return count;
    }
}
