namespace Tidhold.Server.Files;

/// <summary>
/// Tells the names a disk gives from the other ways to write them. Some disks take two names for one: another case on a disk
/// shared by Windows, a short name such as <c>PHOTOS~1</c>, or a dot added at the end. A rule about a folder holds for all of
/// them (ADR 0076).
/// </summary>
internal static class DiskNames
{
    /// <summary>
    /// Whether <paramref name="path"/> leads to <paramref name="folder"/>, to something it holds or to a folder above it, under
    /// a name the disk takes for another one. Paths written the same way are not its business.
    /// </summary>
    /// <param name="home">Folder of the home on the disk.</param>
    /// <param name="path">Path asked for, relative to the home.</param>
    /// <param name="folder">Path of a folder of the home, as the disk names it.</param>
    public static bool MeetUnderAnotherName(string home, string path, string folder)
    {
        var (asked, named) = (path.Split('/'), folder.Split('/'));
        var (parent, hasAlias) = (home, false);
        for (var index = 0; index < Math.Min(asked.Length, named.Length); index++)
        {
            if (!string.Equals(asked[index], named[index], StringComparison.Ordinal))
            {
                if (!MayBeAlias(asked[index], named[index]) || !IsAlias(parent, asked[index]))
                {
                    return false;
                }

                hasAlias = true;
            }

            parent = Path.Combine(parent, named[index]);
        }

        return hasAlias;
    }

    /// <summary>The path of an existing entry with the names the disk gives, or null when one of them is only an alias of another kind.</summary>
    /// <param name="home">Folder of the home on the disk.</param>
    /// <param name="path">Path relative to the home.</param>
    public static string? RealPathOf(string home, string path)
    {
        var (parent, real) = (home, new List<string>());
        foreach (var name in path.Split('/'))
        {
            var names = NamesIn(parent);
            if ((names.Find(known => string.Equals(known, name, StringComparison.Ordinal)) ?? names.Find(known => string.Equals(known, name, StringComparison.OrdinalIgnoreCase))) is not { } found)
            {
                return null;
            }

            real.Add(found);
            parent = Path.Combine(parent, found);
        }

        return string.Join('/', real);
    }

    // Spares the reading of the folder for the names that have nothing in common.
    private static bool MayBeAlias(string asked, string named) =>
        asked.Contains('~', StringComparison.Ordinal) || string.Equals(asked.TrimEnd('.', ' '), named.TrimEnd('.', ' '), StringComparison.OrdinalIgnoreCase);

    // The disk opens it, and does not list it.
    private static bool IsAlias(string parent, string name) =>
        Path.Exists(Path.Combine(parent, name)) && !NamesIn(parent).Contains(name, StringComparer.Ordinal);

    private static List<string> NamesIn(string folder) => [.. Directory.EnumerateFileSystemEntries(folder).Select(entry => Path.GetFileName(entry))];
}
