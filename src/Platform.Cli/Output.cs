using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Platform.Core;

namespace Platform.Cli;

public static class Output
{
    public const int Failed = 1, NotFound = 2, Rejected = 3, NotAllowed = 4;

    public static int Show<T>(Result<T> result, bool json, JsonTypeInfo<T> type, Action<T> text)
    {
        if (!result.Ok)
        {
            return Fail(result.Errors);
        }

        Print(result.Value!, json, type, text);
        return 0;
    }

    public static int Fail(System.Collections.Immutable.ImmutableArray<Error> errors)
    {
        foreach (var error in errors)
        {
            Console.Error.WriteLine("error: " + (error.Field.Length == 0 ? "" : error.Field + ": ") + error.Message);
        }

        return ExitCode(errors.Max(e => e.Fault));
    }

    public static int ExitCode(Fault fault) => fault switch
    {
        Fault.Forbidden => NotAllowed,
        Fault.NotFound => NotFound,
        _ => Rejected,
    };

    public static void Json<T>(T value, JsonTypeInfo<T> type) => Console.WriteLine(JsonSerializer.Serialize(value, type));

    public static void Table(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string?>> rows, string empty)
    {
        var all = rows.Select(r => r.Select(c => c ?? "").ToArray()).ToList();
        if (all.Count == 0)
        {
            Console.WriteLine(empty);
            return;
        }

        var widths = headers.Select((h, i) => Math.Max(h.Length, all.Max(r => i < r.Length ? r[i].Length : 0))).ToArray();
        Console.WriteLine(Line([.. headers], widths));
        all.ForEach(row => Console.WriteLine(Line(row, widths)));
    }

    public static void Fields(params (string Label, string? Value)[] fields)
    {
        var width = fields.Max(f => f.Label.Length);
        foreach (var (label, value) in fields)
        {
            Console.WriteLine(label.PadRight(width) + "  " + value);
        }
    }

    public static string When(DateTimeOffset? at) => at?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "";

    static void Print<T>(T value, bool json, JsonTypeInfo<T> type, Action<T> text)
    {
        if (json)
        {
            Json(value, type);
            return;
        }

        text(value);
    }

    static string Line(string[] cells, int[] widths) =>
        string.Join("  ", cells.Select((c, i) => i == cells.Length - 1 ? c : c.PadRight(widths[i]))).TrimEnd();
}
