using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Telesales.Core;

public static class Panels
{
    public static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(now.UtcDateTime);

    public static DateTimeOffset Start(DateOnly day) => new(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    public static DateTimeOffset End(DateOnly day) => Start(day).AddDays(1);

    public static double Conversion(long wins, long connects) => connects == 0 ? 0 : Math.Round((double)wins / connects, 4);

    public static CallSet Columns(IEnumerable<CallRow> rows)
    {
        var groups = rows.GroupBy(r => r.Agent, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).ToImmutableArray();
        var flat = groups.SelectMany(g => g).ToImmutableArray();
        return new CallSet(
            [.. groups.Select(g => g.Key)],
            Starts(groups.Select(g => g.Count())),
            [.. flat.Select(r => (byte)r.Outcome)],
            [.. flat.Select(r => (byte)r.At.UtcDateTime.Hour)],
            [.. flat.Select(r => r.Seconds)]);
    }

    public static ImmutableArray<int> Starts(IEnumerable<int> counts)
    {
        var starts = ImmutableArray.CreateBuilder<int>();
        var at = 0;
        starts.Add(at);
        foreach (var count in counts)
        {
            at += count;
            starts.Add(at);
        }

        return starts.ToImmutable();
    }

    public static Panel Build(DateOnly day, PanelData data)
    {
        var set = Columns(data.Calls);
        var sums = SimdSums.Of(set);
        var total = sums.Total;
        return new Panel(day, total.Calls, total.Connects, total.Wins, Conversion(total.Wins, total.Connects), data.CallbacksDue, total.Seconds,
            [.. set.Agents.Select((agent, i) => Row(agent, sums.Agents[i]))], sums.Hours);
    }

    static AgentRow Row(string agent, Tally tally) =>
        new(agent, tally.Calls, tally.Connects, tally.Wins, tally.Seconds, Conversion(tally.Wins, tally.Connects));
}
