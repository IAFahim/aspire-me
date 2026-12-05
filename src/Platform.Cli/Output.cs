using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Platform.Cli;

/// <summary>How every module prints: aligned plain-text tables for people, <c>--json</c> for scripts.</summary>
public static class Output
{
    public static void Json<T>(T value, JsonTypeInfo<T> typeInfo) =>
        Console.WriteLine(JsonSerializer.Serialize(value, typeInfo));

    /// <summary>Prints rows under headers, columns padded to the widest cell. Prints <paramref name="empty"/> when there are none.</summary>
    public static void Table(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string?>> rows, string empty)
    {
        var all = rows.Select(r => r.Select(c => c ?? "").ToArray()).ToList();
        if (all.Count == 0)
        {
            Console.WriteLine(empty);
            return;
        }

        var widths = headers.Select((h, i) => Math.Max(h.Length, all.Max(r => i < r.Length ? r[i].Length : 0))).ToArray();
        Console.WriteLine(Line(headers.ToArray(), widths));
        foreach (var row in all)
        {
            Console.WriteLine(Line(row, widths));
        }
    }

    /// <summary>Label/value pairs, labels padded.</summary>
    public static void Fields(params (string Label, string? Value)[] fields)
    {
        var width = fields.Max(f => f.Label.Length);
        foreach (var (label, value) in fields)
        {
            Console.WriteLine($"{label.PadRight(width)}  {value}");
        }
    }

    public static string When(DateTimeOffset? at) => at?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "";

    private static string Line(string[] cells, int[] widths) =>
        string.Join("  ", cells.Select((c, i) => i == cells.Length - 1 ? c : c.PadRight(widths[i]))).TrimEnd();
}
