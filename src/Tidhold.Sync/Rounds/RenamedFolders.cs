namespace Tidhold.Sync.Rounds;

/// <summary>
/// Tells which folders of one side have a new name, by the files they hold. The names alone do not: the old one may be used
/// again at once, by another folder.
/// </summary>
internal static class RenamedFolders
{
    // Files with the same name, length and date in more places than this say nothing of where a folder went.
    private const int MostPlaces = 8;

    /// <summary>The highest folders that moved, with their old and new paths. The new one is empty for the top.</summary>
    /// <param name="held">The files of the side now, with their versions.</param>
    /// <param name="agreed">Those it held at the end of the last round.</param>
    public static IReadOnlyList<(string From, string To)> Find(IReadOnlyDictionary<string, string> held, IReadOnlyDictionary<string, string> agreed)
    {
        var gone = agreed.Where(file => !Has(held, file)).ToList();
        if (gone.Count == 0)
        {
            return [];
        }

        var places = held.Where(file => !Has(agreed, file)).ToLookup(file => (file.Value, NameOf(file.Key)), file => file.Key);
        var votes = new Dictionary<(string From, string To), int>();
        foreach (var (path, version) in gone)
        {
            var found = places[(version, NameOf(path))].Take(MostPlaces + 1).ToList();
            foreach (var pair in found.Count > MostPlaces ? [] : found.SelectMany(place => FoldersAbove(path, place)))
            {
                votes[pair] = votes.GetValueOrDefault(pair) + 1;
            }
        }

        // Most of what the folder held went there: one file moved out of a full folder is no new name for it.
        var totals = votes.Keys.Select(pair => pair.From).Distinct(StringComparer.Ordinal).ToDictionary(from => from, _ => 0, StringComparer.Ordinal);
        foreach (var path in totals.Count == 0 ? [] : agreed.Keys)
        {
            for (var above = ParentOf(path); above.Length > 0; above = ParentOf(above))
            {
                if (totals.TryGetValue(above, out var total))
                {
                    totals[above] = total + 1;
                }
            }
        }

        var moved = votes.Where(vote => vote.Value * 2 >= totals[vote.Key.From]).Select(vote => vote.Key).ToHashSet();
        return [.. moved.Where(pair => !(HaveTheSameName(pair) && moved.Contains((ParentOf(pair.From), ParentOf(pair.To)))))];
    }

    // As long as the folders have the same name on the way up, one above them may be the one that was renamed.
    private static IEnumerable<(string From, string To)> FoldersAbove(string path, string place)
    {
        var pair = (From: ParentOf(path), To: ParentOf(place));
        while (pair.From.Length > 0)
        {
            yield return pair;
            if (!HaveTheSameName(pair))
            {
                yield break;
            }

            pair = (ParentOf(pair.From), ParentOf(pair.To));
        }
    }

    private static bool HaveTheSameName((string From, string To) pair) => string.Equals(NameOf(pair.From), NameOf(pair.To), StringComparison.Ordinal);

    private static bool Has(IReadOnlyDictionary<string, string> files, KeyValuePair<string, string> file) =>
        files.TryGetValue(file.Key, out var version) && string.Equals(version, file.Value, StringComparison.Ordinal);

    private static string NameOf(string path) => path[(path.LastIndexOf('/') + 1)..];

    private static string ParentOf(string path) => path.LastIndexOf('/') is > 0 and var end ? path[..end] : string.Empty;
}
