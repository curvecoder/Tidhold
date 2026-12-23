using System.Globalization;

namespace Tidhold.Ctl.Backups;

/// <summary>Writes a number of bytes the way an administrator reads it in a terminal: 512 B, 3.4 MB, 1.2 TB.</summary>
internal static class ByteSizeFormatter
{
    private const double Step = 1024;
    private static readonly string[] Units = ["B", "kB", "MB", "GB", "TB", "PB"];

    public static string Format(long bytes)
    {
        double value = bytes;
        var unit = 0;
        while (Math.Abs(value) >= Step && unit < Units.Length - 1)
        {
            value /= Step;
            unit++;
        }

        return unit == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{bytes} B")
            : string.Create(CultureInfo.InvariantCulture, $"{value:0.#} {Units[unit]}");
    }
}
