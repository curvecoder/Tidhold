namespace Tidhold.Sync.Local;

/// <summary>Finds where a path really leads. The system names the place of a mounted disk without any link in it.</summary>
internal static class LinkResolver
{
    /// <summary>The path with every link on the way replaced by what it leads to. What does not exist is left as it is.</summary>
    /// <exception cref="IOException">Links that lead to each other.</exception>
    public static string Resolve(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var found = Path.GetPathRoot(full) ?? string.Empty;
        foreach (var name in full[found.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            var folder = new DirectoryInfo(Path.Combine(found, name));

            // The end of a link may itself be reached through another one.
            found = folder.LinkTarget is not null && folder.ResolveLinkTarget(returnFinalTarget: true) is { } target ? Resolve(target.FullName) : folder.FullName;
        }

        return found;
    }
}
