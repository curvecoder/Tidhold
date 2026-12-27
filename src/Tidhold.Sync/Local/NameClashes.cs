using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Local;

/// <summary>
/// Names of the server this computer cannot hold: refused characters, or two names that differ only by case. They are left
/// alone on both sides and reported.
/// </summary>
internal static class NameClashes
{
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
