using System.Globalization;
using System.IO.Enumeration;
using System.Text;
using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Local;

/// <summary>
/// A pattern of the files, or of the folders, the user keeps out of the synchronisation (ADR 0069). A name alone is looked for
/// at any depth. With a "/", the pattern is a path from the top of the synchronised folder.
/// </summary>
/// <param name="IsFolder">Whether it is about folders, with all they hold, rather than files.</param>
/// <param name="Pattern">A name or a path, where "*" stands for any characters and "?" for one.</param>
internal sealed record ExclusionFilter(bool IsFolder, string Pattern)
{
    /// <summary>Whether it is a name, looked for at any depth, rather than a path.</summary>
    public bool IsName => !Pattern.Contains('/', StringComparison.Ordinal);

    // Two that differ by their case leave out the same.
    public bool Equals(ExclusionFilter? other) => other is not null && IsFolder == other.IsFolder && string.Equals(Pattern, other.Pattern, StringComparison.OrdinalIgnoreCase);

    public override int GetHashCode() => HashCode.Combine(IsFolder, StringComparer.OrdinalIgnoreCase.GetHashCode(Pattern));

    /// <summary>
    /// The filter of one path. Its name may be one the server refuses, with letters nobody can see or type: each of them
    /// becomes a "?". Like every filter it leaves the case aside, so it may also match a neighbour, which the caller looks for.
    /// </summary>
    public static ExclusionFilter At(string path, bool isFolder)
    {
        var pattern = string.Concat(path.Select(letter => letter is '*' or '\\' || char.GetUnicodeCategory(letter) is UnicodeCategory.Control or UnicodeCategory.Format ? '?' : letter));
        return new ExclusionFilter(isFolder, pattern.Contains('/', StringComparison.Ordinal) ? pattern : $"/{pattern}");
    }

    /// <summary>The same filter once a folder above has a new path, or null when it is not about what that folder holds.</summary>
    public ExclusionFilter? Under(string from, string to)
    {
        var (parts, old) = (Pattern.TrimStart('/').Split('/'), from.Split('/'));
        if (old.Length >= parts.Length || !AreLike(parts[..old.Length], old) || AreLike(parts[..old.Length], to.Split('/')))
        {
            return null;
        }

        var below = string.Join('/', parts[old.Length..]);
        return new ExclusionFilter(IsFolder, to.Length == 0 && old.Length + 1 == parts.Length ? $"/{below}" : $"{to}/{below}".TrimStart('/'));
    }

    /// <summary>
    /// The same filter under the new name of a folder above, when one was renamed (ADR 0069). Without it, what the filter
    /// leaves out would be sent or downloaded as new.
    /// </summary>
    /// <param name="side">What the computer, or the server, holds now.</param>
    /// <param name="held">The same names, without regard to case.</param>
    /// <param name="agreed">What both held at the end of the last round.</param>
    public IEnumerable<ExclusionFilter> FollowRenames(IReadOnlyCollection<(string Path, EntryKind Kind)> side, IReadOnlySet<string> held, IReadOnlyDictionary<string, AgreedEntry> agreed)
    {
        var parts = Pattern.TrimStart('/').Split('/');
        for (var above = 1; above < parts.Length; above++)
        {
            var (folder, below) = (parts[..above], parts[above..]);
            if (!agreed.Any(entry => entry.Value.Kind == EntryKind.Folder && !held.Contains(entry.Key) && AreLike(folder, entry.Key.Split('/'))))
            {
                continue;
            }

            foreach (var (path, _) in side.Where(entry => entry.Kind == EntryKind.Unavailable || IsFolder == (entry.Kind == EntryKind.Folder)))
            {
                var names = path.Split('/');
                var top = string.Join('/', names.SkipLast(below.Length));
                if (top.Length > 0 && !agreed.ContainsKey(top) && AreLike(below, names[^below.Length..]))
                {
                    yield return new ExclusionFilter(IsFolder, $"{top}/{string.Join('/', below)}");
                }
            }
        }
    }

    /// <summary>Reads what the user wrote, or returns null when no file could have such a name.</summary>
    public static ExclusionFilter? Read(string text, bool isFolder, LocalNames names)
    {
        var written = text.Trim().Replace('\\', '/');
        var path = string.Join('/', written.Split('/').Select(part => part.Trim()).Where(part => part.Length > 0)).Normalize(NormalizationForm.FormC);
        if (!names.CanHold(path.Replace('*', 'x').Replace('?', 'x')))
        {
            return null;
        }

        var isAtTheTop = written.StartsWith('/') && !path.Contains('/', StringComparison.Ordinal);
        return new ExclusionFilter(isFolder, isAtTheTop ? $"/{path}" : path);
    }

    /// <summary>Whether one of the filters keeps an entry out, by itself or by a folder above it.</summary>
    /// <param name="filters">The filters of the user.</param>
    /// <param name="path">Path from the top of the synchronised folder.</param>
    /// <param name="kind">What the entry is. One that cannot be read may be either.</param>
    public static bool Any(IReadOnlyList<ExclusionFilter> filters, string path, EntryKind kind)
    {
        if (filters.Count == 0 || path.Length == 0)
        {
            return false;
        }

        for (var end = path.IndexOf('/', StringComparison.Ordinal); end > 0; end = path.IndexOf('/', end + 1))
        {
            if (AnyHere(filters, path[..end], EntryKind.Folder))
            {
                return true;
            }
        }

        return AnyHere(filters, path, kind);
    }

    /// <summary>Whether one of the filters keeps an entry out by itself, whatever the folders above it.</summary>
    public static bool AnyHere(IReadOnlyList<ExclusionFilter> filters, string path, EntryKind kind)
    {
        if (filters.Count == 0)
        {
            return false;
        }

        // The copy a conflict made of a file goes with it: kept, it would replace the one that is left out.
        var original = kind == EntryKind.File ? ConflictName.OriginalOf(path) : null;
        var depth = path.AsSpan().Count('/') + 1;
        return filters.Any(filter => (kind == EntryKind.Unavailable || filter.IsFolder == (kind == EntryKind.Folder)) && (filter.Matches(path, depth) || (original is not null && filter.Matches(original, depth))));
    }

    // The names of the pattern, from the top, or its only one. A server may leave the pattern out: who reads it drops the filter.
    private readonly string[] _names = Pattern?.TrimStart('/').Split('/') ?? [];

    /// <summary>Whether a name matches the last one of the pattern.</summary>
    public bool EndsLike(string name) => IsLike(_names[^1], name);

    private bool Matches(string path, int depth)
    {
        if (IsName)
        {
            return IsLike(Pattern, path.AsSpan(path.LastIndexOf('/') + 1));
        }

        // The depth first, then from the last name up: every entry of a folder is compared, and most end here.
        if (_names.Length != depth)
        {
            return false;
        }

        var end = path.Length;
        for (var index = _names.Length - 1; index >= 0; index--)
        {
            var start = path.LastIndexOf('/', end - 1, end) + 1;
            if (!IsLike(_names[index], path.AsSpan(start, end - start)))
            {
                return false;
            }

            end = start - 1;
        }

        return true;
    }

    private static bool AreLike(string[] wanted, string[] names) => wanted.Length == names.Length && wanted.Zip(names).All(pair => IsLike(pair.First, pair.Second));

    // Without regard to case, as the other choices of the user.
    private static bool IsLike(string pattern, ReadOnlySpan<char> name) => FileSystemName.MatchesSimpleExpression(pattern, name, ignoreCase: true);
}
