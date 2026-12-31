using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Tidhold.Sync.Local;

/// <summary>The name an entry takes when both sides changed it: <c>Budget (conflict PC 2026-12-26 14-32-05).ods</c>.</summary>
internal static partial class ConflictName
{
    // The most the disks of Linux, and the server, hold in one name. A name of Windows of that many bytes fits there too.
    private const int LongestName = 255;

    // Beyond it, what follows the last point is the end of a title and not the kind of a file: it is shortened as the rest.
    private const int LongestExtension = 32;

    public static string Of(string path, bool isFolder, string computer, DateTimeOffset time, int number)
    {
        var end = path.LastIndexOf('/') + 1;
        var extension = isFolder || Path.GetExtension(path[end..]) is not { Length: <= LongestExtension } kind ? string.Empty : kind;
        var day = time.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture);
        var count = number > 1 ? string.Create(CultureInfo.InvariantCulture, $" {number}") : string.Empty;
        return path[..end] + Marked(path[end..^extension.Length], $" (conflict {computer} {day}{count})", extension);
    }

    /// <summary>Whether <paramref name="path"/> is the copy a conflict made of <paramref name="original"/>, whose name may have been shortened. A copy is never the original.</summary>
    public static bool IsCopyOf(string path, string original, StringComparer comparer)
    {
        if (!MayHaveMark(path) || Mark().IsMatch(original) || Mark().Match(path) is not { Success: true } mark)
        {
            return false;
        }

        var extension = path[(mark.Index + mark.Length)..];
        var end = original.LastIndexOf('/') + 1;
        return original.Length >= end + extension.Length
            && original.EndsWith(extension, StringComparison.OrdinalIgnoreCase)
            && comparer.Equals(path, original[..end] + Marked(original[end..^extension.Length], mark.Value, extension));
    }

    /// <summary>
    /// The path an entry had before the conflict, or null when its name is not one of a conflict. A name that left no room for
    /// the mark comes back shortened: <see cref="IsCopyOf"/> recognises it.
    /// </summary>
    public static string? OriginalOf(string path) => MayHaveMark(path) && Mark().Match(path) is { Success: true } mark ? path.Remove(mark.Index, mark.Length) : null;

    /// <summary>When a copy was set aside, to put several of one file in order. The name of the computer comes first in theirs.</summary>
    public static (string Day, int Number) MomentOf(string path)
    {
        var mark = MayHaveMark(path) ? Mark().Match(path) : Match.Empty;
        return (mark.Groups["day"].Value, int.TryParse(mark.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 1);
    }

    // Asked of every file of a comparison, for a name that almost none has.
    private static bool MayHaveMark(string path) => path.Contains(" (conflict ", StringComparison.Ordinal);

    // Shortened by whole characters: half of one is not a name.
    private static string Marked(string stem, string mark, string extension)
    {
        var room = LongestName - Encoding.UTF8.GetByteCount(mark) - Encoding.UTF8.GetByteCount(extension);
        var kept = 0;
        foreach (var rune in stem.EnumerateRunes())
        {
            room -= rune.Utf8SequenceLength;
            if (room < 0)
            {
                break;
            }

            kept += rune.Utf16SequenceLength;
        }

        return stem[..kept] + mark + extension;
    }

    [GeneratedRegex(@" \(conflict [^/]+ (?<day>\d{4}-\d{2}-\d{2} \d{2}-\d{2}-\d{2})( (?<number>\d+))?\)(?=(\.[^./]*)?$)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Mark();
}
