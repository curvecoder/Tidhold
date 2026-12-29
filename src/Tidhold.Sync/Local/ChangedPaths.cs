namespace Tidhold.Sync.Local;

/// <summary>
/// The places of the folder where the system told of a change since they were last read (ADR 0071). Without a watch that
/// can be trusted, every place may have changed.
/// </summary>
internal sealed class ChangedPaths
{
    // Above it, reading the whole folder is about as fast, and the list stays small in memory.
    private const int Maximum = 10_000;

    private readonly Lock _lock = new();
    private HashSet<string>? _paths;
    private bool _isWatching;

    /// <summary>The system tells of every change from now on. What happened before is unknown.</summary>
    public void BeginWatch() => Set(isWatching: true);

    /// <summary>The system no longer tells of the changes.</summary>
    public void EndWatch() => Set(isWatching: false);

    /// <summary>Notes a change at a path, from the top of the folder.</summary>
    public void Note(string path)
    {
        lock (_lock)
        {
            if (_paths is not null && _paths.Add(path) && _paths.Count > Maximum)
            {
                _paths = null;
            }
        }
    }

    /// <summary>Notes that anything may have changed.</summary>
    public void NoteAll()
    {
        lock (_lock)
        {
            _paths = null;
        }
    }

    /// <summary>Whether the whole folder must be read.</summary>
    public bool IsEverywhere
    {
        get
        {
            lock (_lock)
            {
                return !_isWatching || _paths is null;
            }
        }
    }

    /// <summary>The paths noted since the last call, or null when the whole folder must be read.</summary>
    public IReadOnlyCollection<string>? Take()
    {
        lock (_lock)
        {
            var taken = _isWatching ? _paths : null;
            _paths = new HashSet<string>(StringComparer.Ordinal);
            return taken;
        }
    }

    private void Set(bool isWatching)
    {
        lock (_lock)
        {
            (_isWatching, _paths) = (isWatching, null);
        }
    }
}
