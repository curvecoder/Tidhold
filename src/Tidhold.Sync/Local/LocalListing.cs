using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Local;

/// <summary>
/// What the folder holds, kept between two rounds so that only the places that changed are read again (ADR 0071). In doubt,
/// and at regular intervals, the whole folder is.
/// </summary>
internal sealed class LocalListing(SyncFolder folder, LocalNames names, TimeProvider clock, TimeSpan fullInterval)
{
    // What each folder holds, by its path: the top is the empty one.
    private Dictionary<string, Dictionary<string, LocalEntry>>? _held;
    private IReadOnlySet<string> _otherDisks = new HashSet<string>(StringComparer.Ordinal);
    private IReadOnlyList<ExclusionFilter> _filters = [];
    private long _readAt;

    // Folders that could not be read. Nothing tells that they can be again, so each reading tries.
    private readonly HashSet<string> _unread = new(StringComparer.Ordinal);

    /// <summary>Forgets it all: the next reading is a full one.</summary>
    public void Forget() => _held = null;

    /// <summary>Every entry of the folder. The caller may change what it receives.</summary>
    public Dictionary<string, LocalEntry> ToEntries()
    {
        var entries = new Dictionary<string, LocalEntry>(_held?.Values.Sum(below => below.Count) ?? 0, StringComparer.Ordinal);
        foreach (var (path, entry) in (_held ?? new(StringComparer.Ordinal)).Values.SelectMany(below => below))
        {
            entries[path] = entry;
        }

        return entries;
    }

    /// <summary>What it holds at a path, or null.</summary>
    public LocalEntry? Find(string path) => _held?.GetValueOrDefault(SyncFolder.ParentOf(path))?.GetValueOrDefault(path);

    /// <summary>Whether the folder of an entry holds the same name in another case.</summary>
    public bool HoldsAnotherCaseOf(string path, StringComparer comparer) =>
        _held?.GetValueOrDefault(SyncFolder.ParentOf(path))?.Keys.Any(held => comparer.Equals(held, path) && !string.Equals(held, path, StringComparison.Ordinal)) == true;

    /// <summary>Whether reading only the places that changed is enough.</summary>
    /// <param name="changes">Where the system told of a change.</param>
    /// <param name="otherDisks">Folders where another disk is mounted.</param>
    public bool CanFollow(ChangedPaths changes, IReadOnlySet<string> otherDisks) => _held is not null && !changes.IsEverywhere && IsCurrent(otherDisks);

    private bool IsCurrent(IReadOnlySet<string> otherDisks) => clock.GetElapsedTime(_readAt) < fullInterval && otherDisks.SetEquals(_otherDisks) && _filters.SequenceEqual(folder.Filters);

    /// <summary>
    /// Brings it up to date. Returns the entries that are new, different or gone (null), or null when the whole folder was read.
    /// </summary>
    /// <param name="changes">Where the system told of a change.</param>
    /// <param name="mustReadAll">Whether what is kept may not be used.</param>
    /// <param name="otherDisks">Folders where another disk is mounted.</param>
    /// <param name="cancellationToken">Stops the reading, which then starts over.</param>
    public IReadOnlyDictionary<string, LocalEntry?>? Refresh(ChangedPaths changes, bool mustReadAll, IReadOnlySet<string> otherDisks, CancellationToken cancellationToken)
    {
        var paths = changes.Take();
        var held = _held;

        // Until the end, so that a reading cut in the middle is never taken for a whole one.
        _held = null;
        var isUsable = !mustReadAll && paths is not null && held is not null && IsCurrent(otherDisks);
        List<string> places = [.. (paths ?? []).Union(_unread, StringComparer.Ordinal)];
        _unread.Clear();
        if (isUsable && new Reader(folder, names, otherDisks, held ?? new(StringComparer.Ordinal), _unread, cancellationToken) is var reader && reader.Follow(places))
        {
            _held = held;
            return reader.Changed;
        }

        (_readAt, _otherDisks, _filters) = (clock.GetTimestamp(), otherDisks, folder.Filters);
        _unread.Clear();
        _held = LocalScanner.ScanFolders(folder, names, otherDisks, _unread, cancellationToken);
        return null;
    }

    /// <summary>One reading of the places that changed.</summary>
    private sealed class Reader(SyncFolder folder, LocalNames names, IReadOnlySet<string> otherDisks, Dictionary<string, Dictionary<string, LocalEntry>> held, HashSet<string> unread, CancellationToken cancellationToken)
    {
        private readonly HashSet<string> _read = new(StringComparer.Ordinal);

        public Dictionary<string, LocalEntry?> Changed { get; } = new(StringComparer.Ordinal);

        /// <summary>Reads each place again. False when a path cannot be found among what is kept.</summary>
        public bool Follow(IReadOnlyCollection<string> paths)
        {
            foreach (var path in paths.Order(StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var parent = SyncFolder.ParentOf(path);
                var known = parent;
                while (!held.ContainsKey(known))
                {
                    known = SyncFolder.ParentOf(known);
                }

                Read(known);

                // Gone since, or left alone with all it holds. Still there but not listed, it was told of by another name, as
                // the short ones of Windows.
                if (held.ContainsKey(known) && IsUnderAnotherName(known, path))
                {
                    return false;
                }

                // A folder is told of when it is made, renamed or deleted: another one may have taken its name.
                if (held.ContainsKey(path))
                {
                    ReadBelow(path);
                }
            }

            return true;
        }

        private bool IsUnderAnotherName(string known, string wanted)
        {
            var start = known.Length == 0 ? 0 : known.Length + 1;
            var end = wanted.IndexOf('/', start);
            var next = end < 0 ? wanted : wanted[..end];
            return held.TryGetValue(known, out var entries) && !entries.ContainsKey(next) && !names.IsIgnored(next[start..]) && Path.Exists(Path.Combine(folder.Root, next));
        }

        private void ReadBelow(string path)
        {
            Read(path);
            if (!held.TryGetValue(path, out var entries))
            {
                return;
            }

            foreach (var below in entries.Keys.Where(held.ContainsKey).ToList())
            {
                ReadBelow(below);
            }
        }

        // Once for each folder: what changes after that is told of again.
        private void Read(string path)
        {
            if (!_read.Add(path))
            {
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (LocalScanner.ReadFolder(folder, names, otherDisks, path) is not { } now)
            {
                unread.Add(path);
                var unavailable = new LocalEntry(EntryKind.Unavailable);
                held[SyncFolder.ParentOf(path)][path] = unavailable;
                Changed[path] = unavailable;
                Drop(path);
                return;
            }

            var before = held.GetValueOrDefault(path) ?? new(StringComparer.Ordinal);
            held[path] = now;
            foreach (var gone in before.Keys.Where(entry => !now.ContainsKey(entry)))
            {
                Changed[gone] = null;
                Drop(gone);
            }

            foreach (var (entry, found) in now.Where(entry => entry.Value != before.GetValueOrDefault(entry.Key)))
            {
                Changed[entry] = found;
                Drop(entry);
                if (LocalScanner.IsRead(folder, entry, found))
                {
                    Read(entry);
                }

                // Tried again for nothing.
                if (now[entry] == before.GetValueOrDefault(entry))
                {
                    Changed.Remove(entry);
                }
            }
        }

        // What was below a folder that is gone, or is no longer one.
        private void Drop(string path)
        {
            if (!held.Remove(path, out var entries))
            {
                return;
            }

            foreach (var entry in entries.Keys)
            {
                Changed.TryAdd(entry, null);
                Drop(entry);
            }
        }
    }
}
