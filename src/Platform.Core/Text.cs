using System;
namespace Platform.Core;

public static class Text
{
    public static bool IsName(string? value, int max) =>
        value is { Length: > 0 } && value.Length <= max && AllNameChars(value);

    public static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static bool Fits(string? value, int max) => value is null || value.Length <= max;

    static bool AllNameChars(string value)
    {
        foreach (var c in value)
        {
            if (!IsNameChar(c))
            {
                return false;
            }
        }

        return true;
    }

    static bool IsNameChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.';
}
