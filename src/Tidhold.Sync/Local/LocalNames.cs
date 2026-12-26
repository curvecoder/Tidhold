using System.IO.Enumeration;
using System.Text;

namespace Tidhold.Sync.Local;

/// <summary>What a path from the server may be called on this computer, and what the computer keeps for itself.</summary>
/// <param name="IsWindows">Whether names follow the rules of Windows.</param>
/// <param name="Ignored">Patterns of the names left alone.</param>
internal sealed record LocalNames(bool IsWindows, IReadOnlyList<string> Ignored)
{
    private static readonly char[] RefusedByWindows = ['<', '>', ':', '"', '|', '?', '*', '\\'];
    private static readonly string[] Devices =
    [
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    ];

    /// <summary>The rules of this computer.</summary>
    public static LocalNames Of(SyncSettings settings) =>
        new(OperatingSystem.IsWindows(), settings.IgnoredNames.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>How the disk compares two names.</summary>
    public StringComparer Comparer => IsWindows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>
    /// Whether a path can be written below the synchronised folder. It also keeps a server that was tampered with from
    /// naming a place outside of it.
    /// </summary>
    public bool CanHold(string path) => path.Length > 0 && Array.TrueForAll(path.Split('/'), CanHoldName) && IsComposed(path);

    /// <summary>
    /// Whether a name is written as the server writes it, with é in one character. A name that is not valid Unicode, which
    /// Windows accepts, is not.
    /// </summary>
    public static bool IsComposed(string name)
    {
        for (var index = 0; index < name.Length; index += char.IsSurrogate(name[index]) ? 2 : 1)
        {
            if (char.IsSurrogate(name[index]) && !(index + 1 < name.Length && char.IsSurrogatePair(name[index], name[index + 1])))
            {
                return false;
            }
        }

        return name.IsNormalized(NormalizationForm.FormC);
    }

    /// <summary>Whether a name is one the user asked to leave alone, or the folder the synchronisation keeps for itself.</summary>
    public bool IsIgnored(string name) =>
        string.Equals(name, SyncFolder.OwnFolderName, StringComparison.OrdinalIgnoreCase)
        || Ignored.Any(pattern => FileSystemName.MatchesSimpleExpression(pattern, name, ignoreCase: true));

    private bool CanHoldName(string name)
    {
        if (name.Length is 0 or > 255 || name is "." or ".." || name.Any(letter => char.IsControl(letter) || letter == '/'))
        {
            return false;
        }

        return !IsWindows
            || (name.IndexOfAny(RefusedByWindows) < 0
                && name[^1] is not ('.' or ' ')
                && !Devices.Contains(name.Split('.')[0].TrimEnd(' '), StringComparer.OrdinalIgnoreCase));
    }
}
