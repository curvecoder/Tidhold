using System.Globalization;
using System.Text.RegularExpressions;

namespace Tidhold.Sync.Local;

/// <summary>The name an entry takes when both sides changed it: <c>Budget (conflict PC 2026-12-26 14-32-05).ods</c>.</summary>
internal static partial class ConflictName
{
    public static string Of(string path, bool isFolder, string computer, DateTimeOffset time, int number)
    {
        var end = path.LastIndexOf('/') + 1;
        var extension = isFolder ? string.Empty : Path.GetExtension(path[end..]);
        var day = time.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture);
        var count = number > 1 ? string.Create(CultureInfo.InvariantCulture, $" {number}") : string.Empty;
        return $"{path[..^extension.Length]} (conflict {computer} {day}{count}){extension}";
    }

    /// <summary>The path an entry had before the conflict, or null when its name is not one of a conflict.</summary>
    public static string? OriginalOf(string path) => Mark().Match(path) is { Success: true } mark ? path.Remove(mark.Index, mark.Length) : null;

    [GeneratedRegex(@" \(conflict [^/]+ \d{4}-\d{2}-\d{2} \d{2}-\d{2}-\d{2}( \d+)?\)(?=(\.[^./]*)?$)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Mark();
}
