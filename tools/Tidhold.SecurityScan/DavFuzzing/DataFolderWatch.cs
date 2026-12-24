namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>
/// Finds what a run wrote outside the account. Started before the run, it notes the top level of the data folder and the
/// entries named by the fuzzer (<see cref="DavFuzzMarker"/>) around it. After the run, a new entry at the top of the data
/// folder that the server does not create itself, or a new entry named by the fuzzer outside the data folder, means a
/// request escaped the account. Accounts live below the data folder (Tidhold:Files:DefaultLocationFolder), and the
/// storage locations elsewhere are checked by the <c>check</c> command.
/// </summary>
internal sealed class DataFolderWatch
{
    private static readonly EnumerationOptions Listing = new() { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };

    private readonly string _data;
    private readonly DavFuzzSettings _settings;
    private readonly HashSet<string> _dataEntries;
    private readonly HashSet<string> _markedOutside;

    private DataFolderWatch(string dataFolder, DavFuzzSettings settings)
    {
        _data = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataFolder));
        _settings = settings;
        _dataEntries = new HashSet<string>(TopLevel(_data), StringComparer.OrdinalIgnoreCase);
        _markedOutside = new HashSet<string>(MarkedOutside(), StringComparer.OrdinalIgnoreCase);
    }

    public static DataFolderWatch Start(string dataFolder, DavFuzzSettings settings) => new(dataFolder, settings);

    /// <summary>Lists what appeared at the top of the data folder, or outside it, since the watch started.</summary>
    /// <returns>One line for each entry that should not be there, empty when the run stayed in the account.</returns>
    public IReadOnlyList<string> FindProblems()
    {
        var atTop = TopLevel(_data)
            .Where(entry => !_dataEntries.Contains(entry) && !IsExpected(Path.GetFileName(entry)))
            .Select(entry => $"{entry} appeared at the top of the data folder during the WebDAV fuzzing.");
        var outside = MarkedOutside()
            .Where(entry => !_markedOutside.Contains(entry))
            .Select(entry => $"{entry} was written outside the data folder during the WebDAV fuzzing.");
        return [.. atTop, .. outside];
    }

    private bool IsExpected(string name) => _settings.ExpectedDataEntryPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    // The data folder's parent is searched in depth, since a traversal from an account lands a few levels up at most. The
    // folders above it only at their top level: searching a whole drive would take minutes.
    private List<string> MarkedOutside()
    {
        var parent = Path.GetDirectoryName(_data);
        if (parent is null)
        {
            return [];
        }

        var above = new List<string>();
        for (var folder = Path.GetDirectoryName(parent); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            above.AddRange(TopLevel(folder).Where(IsMarked));
        }

        return [.. Below(parent).Where(IsMarked), .. above];
    }

    private List<string> Below(string root)
    {
        var found = new List<string>();
        var pending = new Stack<(string Folder, int Depth)>([(root, 0)]);
        while (pending.TryPop(out var current))
        {
            var entries = TopLevel(current.Folder);
            found.AddRange(entries);
            if (current.Depth >= _settings.OutsideSearchDepth)
            {
                continue;
            }

            foreach (var folder in entries.Where(Directory.Exists).Where(folder => !string.Equals(folder, _data, StringComparison.OrdinalIgnoreCase)))
            {
                pending.Push((folder, current.Depth + 1));
            }
        }

        return found;
    }

    private static List<string> TopLevel(string folder)
    {
        try
        {
            return [.. Directory.EnumerateFileSystemEntries(folder, "*", Listing)];
        }
        catch (Exception exception) when (exception is DirectoryNotFoundException or IOException)
        {
            // Other programs write beside the data folder (builds, other test runs) and may delete a folder while it is
            // listed. What they delete was not written by the fuzzer, so the folder is skipped.
            return [];
        }
    }

    private static bool IsMarked(string entry) => Path.GetFileName(entry).Contains(DavFuzzMarker.Prefix, StringComparison.OrdinalIgnoreCase);
}
