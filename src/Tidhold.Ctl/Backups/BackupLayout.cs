using System.Globalization;
using System.Text.RegularExpressions;

namespace Tidhold.Ctl.Backups;

/// <summary>
/// The folders of the destination and of a copy (ADR 0050). They are a format the restore reads, not choices:
/// <c>&lt;destination&gt;/20261223-033000/</c> holds <c>manifest.json</c>, <c>database/tidhold.db</c>, <c>keys/</c>,
/// <c>files/&lt;location id&gt;/</c> and <c>settings/etc/tidhold/</c>.
/// </summary>
internal static partial class BackupLayout
{
    public const string DatabaseFolder = "database";
    public const string KeysFolder = "keys";
    public const string FilesFolder = "files";
    public const string SettingsFolder = "settings";

    /// <summary>A copy being written. One left by a backup that stopped is removed by the next one.</summary>
    public const string PartialPrefix = ".partial-";

    /// <summary>
    /// What a restore set aside, at the root of each folder it put back. Copies leave these folders out: they hold the
    /// state before a restore, which the copies made before it already have.
    /// </summary>
    public const string AsidePrefix = ".tidhold-replaced-";

    /// <summary>Held while a backup or a restore runs, so that two never work on the destination at once.</summary>
    public const string LockFile = ".lock";

    private const string StampFormat = "yyyyMMdd-HHmmss";

    /// <summary>The comparison of paths of the system: Linux names differ by case, Windows names do not.</summary>
    public static StringComparison PathComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>The name of a copy made at <paramref name="time"/>, which sorts in time order.</summary>
    public static string NameOf(DateTimeOffset time) => time.UtcDateTime.ToString(StampFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// Whether <paramref name="name"/> is the name of a copy. A restore takes the name from the command line, so nothing
    /// else, such as <c>..</c>, may reach a path.
    /// </summary>
    public static bool IsCopyName(string name) => CopyNameRegex().IsMatch(name);

    /// <summary>The folder of the aside of a restore made at <paramref name="time"/>.</summary>
    public static string AsideNameOf(DateTimeOffset time) => AsidePrefix + NameOf(time);

    /// <summary>
    /// Where a settings path goes under <see cref="SettingsFolder"/>: the path without its root, so that
    /// <c>/etc/tidhold</c> is found as <c>settings/etc/tidhold</c>.
    /// </summary>
    public static string SettingsFolderOf(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var root = Path.GetPathRoot(full) ?? string.Empty;
        var drive = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, Path.VolumeSeparatorChar);
        var rest = full[root.Length..];
        return drive.Length == 0 ? rest : Path.Combine(drive, rest);
    }

    /// <summary>Whether one of the folders is the other or inside it.</summary>
    public static bool Overlaps(string first, string second) => Holds(first, second) || Holds(second, first);

    /// <summary>Whether <paramref name="inner"/> is <paramref name="folder"/> or inside it.</summary>
    public static bool Holds(string folder, string inner)
    {
        var outer = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        return (Path.TrimEndingDirectorySeparator(Path.GetFullPath(inner)) + Path.DirectorySeparatorChar).StartsWith(outer, PathComparison);
    }

    [GeneratedRegex("^[0-9]{8}-[0-9]{6}(-[0-9]{1,3})?$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CopyNameRegex();
}
