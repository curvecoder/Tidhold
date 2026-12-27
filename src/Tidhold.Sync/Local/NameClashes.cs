using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Local;

/// <summary>
/// Names of the server this computer cannot hold: refused characters, or two names that differ only by case. They are left
/// alone on both sides and reported.
/// </summary>
internal static class NameClashes
{
    /// <summary>
    /// The entries of the computer under the names the server gives them, where only the case differs. The user may write
    /// <c>Photos</c> as <c>photos</c> in a folder that only receives: nothing can tell the server, and it is the same place here.
    /// </summary>
    public static Dictionary<string, LocalEntry> TakeNamesOf(IReadOnlyCollection<string> remote, Dictionary<string, LocalEntry> local, LocalNames names)
    {
        var exact = remote.ToHashSet(StringComparer.Ordinal);
        var given = remote.ToHashSet(names.Comparer);
        var named = new Dictionary<string, LocalEntry>(StringComparer.Ordinal);
        foreach (var (path, entry) in local)
        {
            // A folder of Windows may be set to tell the case apart, and hold two names for one of the server.
            var name = !exact.Contains(path) && given.TryGetValue(path, out var same) && !local.ContainsKey(same) ? same : path;
            if (!named.TryAdd(name, entry))
            {
                named[path] = entry;
            }
        }

        return named;
    }

    /// <summary>Marks those entries as unavailable, in a copy of what the server holds.</summary>
    public static Dictionary<string, RemoteEntry> Mark(
        IReadOnlyDictionary<string, LocalEntry> local, IReadOnlyDictionary<string, RemoteEntry> remote, IReadOnlyDictionary<string, AgreedEntry> agreed, LocalNames names)
    {
        var onDisk = local.Keys.ToHashSet(names.Comparer);
        var first = remote.Keys
            .GroupBy(path => path, names.Comparer)
            .Where(group => group.Skip(1).Any())
            .Select(group => group.OrderByDescending(agreed.ContainsKey).ThenBy(path => path, StringComparer.Ordinal).First())
            .ToHashSet(StringComparer.Ordinal);
        var byName = first.ToHashSet(names.Comparer);
        return remote.ToDictionary(
            entry => entry.Key,
            entry => IsRefused(entry.Key) ? new RemoteEntry(EntryKind.Unavailable) : entry.Value,
            StringComparer.Ordinal);

        bool IsRefused(string path)
        {
            if (!names.CanHold(path) || path.Split('/').Any(names.IsIgnored))
            {
                return true;
            }

            if (local.ContainsKey(path))
            {
                return false;
            }

            // The computer holds the name in another case. Agreed on, it is a rename made here, which the plan sends. New, or
            // changed on the server since, it is another version this computer has no place for: it waits until the name is free.
            if (onDisk.Contains(path))
            {
                return !agreed.TryGetValue(path, out var known) || (known.Kind == EntryKind.File && !string.Equals(known.Tag, remote[path].Tag, StringComparison.Ordinal));
            }

            return byName.Contains(path) && !first.Contains(path);
        }
    }
}
