using System.Collections;
using System.Globalization;

namespace Tidhold.Server.Settings;

/// <summary>Text form of setting values, the same as in the JSON settings files. Lists hold one entry per line.</summary>
internal static class SettingValueFormat
{
    public static bool IsSupported(Type type) =>
        type == typeof(string) || type == typeof(bool) || type == typeof(int) || type == typeof(long) || type == typeof(double)
        || type == typeof(TimeSpan) || type.IsEnum || IsList(type);

    public static bool IsList(Type type) => type == typeof(string[]) || type == typeof(IReadOnlyList<string>);

    public static string? Format(object? value) => value switch
    {
        null => null,
        string text => text,
        bool flag => flag ? "true" : "false",
        TimeSpan span => span.ToString("c", CultureInfo.InvariantCulture),
        IEnumerable<string> list => string.Join('\n', list),
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        IEnumerable => null,
        _ => value.ToString(),
    };

    public static bool TryParse(Type type, string text, out object? value)
    {
        value = null;
        if (type == typeof(string))
        {
            value = text;
            return true;
        }

        if (IsList(type))
        {
            value = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return true;
        }

        return TryParseScalar(type, text.Trim(), out value);
    }

    // A duration without a colon is refused: TimeSpan reads "60" as sixty days, where a person means minutes or seconds.
    private static bool TryParseScalar(Type type, string text, out object? value)
    {
        value = null;
        if (type == typeof(bool) && bool.TryParse(text, out var flag))
        {
            value = flag;
        }
        else if (type == typeof(int) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole))
        {
            value = whole;
        }
        else if (type == typeof(long) && long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var big))
        {
            value = big;
        }
        else if (type == typeof(double) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var real))
        {
            value = real;
        }
        else if (type == typeof(TimeSpan) && text.Contains(':', StringComparison.Ordinal) && TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out var span))
        {
            value = span;
        }
        else if (type.IsEnum && Enum.TryParse(type, text, ignoreCase: true, out var member) && Enum.IsDefined(type, member))
        {
            value = member;
        }

        return value is not null;
    }
}
