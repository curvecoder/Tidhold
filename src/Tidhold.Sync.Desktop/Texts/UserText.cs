using System.Globalization;
using Avalonia;

namespace Tidhold.Sync.Desktop.Texts;

/// <summary>The texts of the interface, in the language shown.</summary>
internal static class UserText
{
    private const double Step = 1024;

    private static readonly string[] Units = ["size.bytes", "size.kilobytes", "size.megabytes", "size.gigabytes", "size.terabytes"];

    public static string Of(string key) => Application.Current is { } application && application.TryGetResource(key, null, out var text) && text is string found ? found : key;

    public static string Of(string key, params object[] values) => string.Format(CultureInfo.CurrentCulture, Of(key), values);

    /// <summary>A size as the site writes it: whole below ten of a unit is given one decimal.</summary>
    public static string OfSize(long bytes)
    {
        var (value, unit) = ((double)bytes, 0);
        while (value >= Step && unit < Units.Length - 1)
        {
            value /= Step;
            unit++;
        }

        return Of(Units[unit], value.ToString(unit > 0 && value < 10 ? "0.0" : "#,0", CultureInfo.CurrentCulture));
    }

    /// <summary>A time left, rounded up: a precise one would change at each second and be wrong anyway.</summary>
    public static string OfRemaining(TimeSpan time)
    {
        if (time.TotalMinutes < 1)
        {
            return Of("progress.underAMinute");
        }

        var minutes = (int)Math.Ceiling(time.TotalMinutes);
        return minutes < 60 ? Of("progress.minutes", minutes) : Of("progress.hours", minutes / 60, minutes % 60);
    }
}
