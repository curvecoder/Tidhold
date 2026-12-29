namespace Tidhold.Sync.Planning;

/// <summary>
/// The folders whose files the server does not let anyone change for now (ADR 0076), with their paths as the synchronised
/// folder tells them. An empty path stands for all of it. Two lists of the same folders are equal.
/// </summary>
internal sealed class LockedFolders : IEquatable<LockedFolders>
{
    public static readonly LockedFolders None = new([]);

    private readonly string[] _paths;

    public LockedFolders(IEnumerable<string> paths) => _paths = [.. paths.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    public bool IsEmpty => _paths.Length == 0;

    /// <summary>Whether the entry is a protected folder or stands in one.</summary>
    public bool Holds(string path) => Array.Exists(_paths, folder => IsAtOrBelow(path, folder));

    /// <summary>Whether the entry cannot be renamed, moved nor deleted: a protected folder holds it, or it holds one.</summary>
    public bool Keeps(string path) => Array.Exists(_paths, folder => IsAtOrBelow(path, folder) || IsAtOrBelow(folder, path));

    /// <summary>The same folders as told from <paramref name="top"/>.</summary>
    public LockedFolders SeenFrom(string top)
    {
        if (IsEmpty || top.Length == 0)
        {
            return this;
        }

        return Holds(top) ? new LockedFolders([string.Empty]) : new LockedFolders(_paths.Where(folder => IsAtOrBelow(folder, top)).Select(folder => folder[(top.Length + 1)..]));
    }

    public bool Equals(LockedFolders? other) => other is not null && _paths.AsSpan().SequenceEqual(other._paths);

    public override bool Equals(object? obj) => Equals(obj as LockedFolders);

    public override int GetHashCode() => _paths.Aggregate(0, (code, path) => HashCode.Combine(code, StringComparer.Ordinal.GetHashCode(path)));

    private static bool IsAtOrBelow(string entry, string above) =>
        above.Length == 0 || string.Equals(entry, above, StringComparison.Ordinal) || entry.StartsWith(above + "/", StringComparison.Ordinal);
}
