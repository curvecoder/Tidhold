using Microsoft.Extensions.Logging.Abstractions;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Tests;

/// <summary>The engine on a real folder with a server in memory, which can change things in the middle of a request.</summary>
internal sealed class EngineFixture : IDisposable
{
    private readonly DirectoryInfo _place;
    private readonly bool _isCopy;

    public EngineFixture(LocalNames? names = null, SyncSettings? settings = null, MemoryServer? server = null)
        : this(Directory.CreateTempSubdirectory("tidhold-sync-tests-"), names, settings, server ?? new MemoryServer(), database: null)
    {
    }

    private EngineFixture(DirectoryInfo place, LocalNames? names, SyncSettings? settings, MemoryServer server, string? database)
    {
        _place = place;
        _isCopy = database is not null;
        Server = server;
        Root = Path.Combine(_place.FullName, "files");
        Directory.CreateDirectory(Root);
        Settings = settings ?? new SyncSettings { SettleTime = TimeSpan.Zero };
        Names = names ?? LocalNames.Of(Settings);
        Folder = new SyncFolder(Root, Names, TimeProvider.System, () => Mounts);
        Database = new SyncDatabase(database ?? Path.Combine(_place.FullName, "state", "sync.db"));
        if (database is null)
        {
            Database.StartOver(Folder.CreateIdentity());
        }

        var executor = new SyncExecutor(Folder, Server, Database, Settings, "PC", TimeProvider.System);
        Round = new SyncRound(Folder, Names, Server, Database, executor, Settings, TimeProvider.System, NullLogger<SyncRound>.Instance);
    }

    public string Root { get; }

    /// <summary>Folders where another disk is mounted.</summary>
    public List<string> Mounts { get; } = [];

    public SyncSettings Settings { get; }

    public LocalNames Names { get; }

    public SyncFolder Folder { get; }

    public SyncDatabase Database { get; }

    public MemoryServer Server { get; }

    public SyncRound Round { get; }

    public Task<SyncResult> RunAsync(bool mayDeleteMany = false) => Round.RunAsync(mayDeleteMany ? int.MaxValue : 0, TestContext.Current.CancellationToken);

    /// <summary>The next start of the program on the same folder, after a stop or after a cut.</summary>
    public EngineFixture Reopen(bool isCut)
    {
        var state = Path.Combine(_place.FullName, "state");
        if (!isCut)
        {
            Database.Dispose();
        }

        // The state as the disk holds it at that moment, while the first program never gets to its end.
        var copy = Path.Combine(_place.FullName, "state-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(copy);
        foreach (var file in Directory.EnumerateFiles(state, "sync.db*").Where(file => !file.EndsWith("-shm", StringComparison.Ordinal)))
        {
            using var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var target = File.Create(Path.Combine(copy, Path.GetFileName(file)));
            source.CopyTo(target);
        }

        return new EngineFixture(_place, Names, Settings, Server, Path.Combine(copy, "sync.db"));
    }

    public string PathOf(string path) => Path.Combine([Root, .. path.Split('/')]);

    public void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(path)) ?? Root);
        File.WriteAllText(PathOf(path), content);
    }

    /// <summary>Files of the folder with their content, or of its trash.</summary>
    public Dictionary<string, string> Read(bool trash = false) =>
        Directory.EnumerateFiles(Root, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.None })
            .Select(file => Path.GetRelativePath(Root, file).Replace('\\', '/'))
            .Where(path => path.StartsWith(SyncFolder.OwnFolderName + (trash ? "/trash" : string.Empty), StringComparison.Ordinal) == trash)
            .ToDictionary(path => path, path => File.ReadAllText(PathOf(path)), StringComparer.Ordinal);

    public void Dispose()
    {
        Database.Dispose();
        if (!_isCopy)
        {
            _place.Delete(recursive: true);
        }
    }
}

/// <summary>A server that holds files in memory and gives a new tag to each version.</summary>
internal sealed class MemoryServer : ISyncServer
{
    private int _version;

    public SortedDictionary<string, (string? Content, string Tag)> Entries { get; } = new(StringComparer.Ordinal);

    /// <summary>What happens on either side while a request is under way, once.</summary>
    public Action? Meanwhile { get; set; }

    /// <summary>Paths that received an entry by a move.</summary>
    public List<string> Moved { get; } = [];

    /// <summary>Contents replaced or deleted, as the versions and the trash of the server keep them.</summary>
    public List<string> Kept { get; } = [];

    /// <summary>Entries the listing leaves out although they are there, as in the middle of a replace.</summary>
    public HashSet<string> Unlisted { get; } = new(StringComparer.Ordinal);

    /// <summary>What each request fails with, or null.</summary>
    public ServerProblem? Failure { get; set; }

    /// <summary>Original date of every file.</summary>
    public DateTimeOffset? ModifiedAt { get; set; }

    public bool IsListingCut { get; set; }

    public DateTimeOffset? Date { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Whether the journal tells of nothing, as when a backup was put back below it.</summary>
    public bool IsSilent { get; set; }

    public bool HasForgotten { get; set; }

    public void Put(string path, string content)
    {
        for (var end = path.IndexOf('/', StringComparison.Ordinal); end > 0; end = path.IndexOf('/', end + 1))
        {
            Entries.TryAdd(path[..end], (null, string.Empty));
        }

        Keep(path);
        _version++;
        Entries[path] = (content, $"\"{_version}\"");
    }

    public Task<ServerTree> ReadTreeAsync(string path, CancellationToken cancellationToken) =>
        Failure is { } problem ? throw new ServerUnavailableException(problem, "The request failed.") : Task.FromResult(new ServerTree("cursor", [.. Entries.Keys.Where(key => !Unlisted.Contains(key)).Where(key => path.Length == 0 || key.StartsWith(path + "/", StringComparison.Ordinal)).Select(Describe)], !IsListingCut));

    // The whole home may have changed: the simplest journal that is always right.
    public Task<ServerChanges> ReadChangesAsync(string cursor, CancellationToken cancellationToken) =>
        Task.FromResult(new ServerChanges(HasForgotten ? string.Empty : cursor, HasForgotten, More: false, HasForgotten || IsSilent ? [] : [new ServerEntry(string.Empty, EntryKind.Folder)]));

    public Task<ServerEntry> ReadEntryAsync(string path, CancellationToken cancellationToken) => Task.FromResult(Describe(path));

    public Task<bool> CreateFolderAsync(string path, CancellationToken cancellationToken)
    {
        Entries.TryAdd(path, (null, string.Empty));
        return Task.FromResult(Entries[path].Content is null);
    }

    public async Task<string?> UploadAsync(string path, FileInfo file, string tag, CancellationToken cancellationToken)
    {
        var content = await File.ReadAllTextAsync(file.FullName, cancellationToken);
        Interrupt();
        if (!Holds(path, tag))
        {
            return null;
        }

        Put(path, content);
        return Entries[path].Tag;
    }

    public async Task<ServerEntry?> DownloadAsync(string path, string tag, string target, CancellationToken cancellationToken)
    {
        if (!Holds(path, tag) || Entries[path].Content is not { } content)
        {
            return null;
        }

        await File.WriteAllTextAsync(target, content, cancellationToken);
        Interrupt();
        return Describe(path);
    }

    public Task<bool> DeleteAsync(string path, string tag, CancellationToken cancellationToken)
    {
        Interrupt();
        if (tag.Length > 0 && !Holds(path, tag))
        {
            return Task.FromResult(false);
        }

        foreach (var entry in Entries.Keys.Where(key => string.Equals(key, path, StringComparison.Ordinal) || key.StartsWith(path + "/", StringComparison.Ordinal)).ToList())
        {
            Keep(entry);
            Entries.Remove(entry);
        }

        return Task.FromResult(true);
    }

    public Task<bool> MoveAsync(string from, string to, string tag, CancellationToken cancellationToken)
    {
        Interrupt();
        if (!Entries.ContainsKey(from) || Entries.ContainsKey(to) || (tag.Length > 0 && !Holds(from, tag)))
        {
            return Task.FromResult(false);
        }

        foreach (var (path, entry) in Entries.Where(entry => string.Equals(entry.Key, from, StringComparison.Ordinal) || entry.Key.StartsWith(from + "/", StringComparison.Ordinal)).ToList())
        {
            Entries.Remove(path);
            Entries[to + path[from.Length..]] = entry;
            Moved.Add(to + path[from.Length..]);
        }

        return Task.FromResult(true);
    }

    public Task ListenAsync(Action onSignal, CancellationToken cancellationToken)
    {
        onSignal();
        return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }

    private void Keep(string path)
    {
        if (Entries.TryGetValue(path, out var entry) && entry.Content is { } content)
        {
            Kept.Add(content);
        }
    }

    private bool Holds(string path, string tag) => string.Equals(Entries.TryGetValue(path, out var entry) ? entry.Tag : string.Empty, tag, StringComparison.Ordinal);

    private ServerEntry Describe(string path)
    {
        if (!Entries.TryGetValue(path, out var entry))
        {
            return new ServerEntry(path, path.Length == 0 ? EntryKind.Folder : EntryKind.Missing);
        }

        return entry.Content is { } content ? new ServerEntry(path, EntryKind.File, entry.Tag, content.Length, ModifiedAt) : new ServerEntry(path, EntryKind.Folder);
    }

    private void Interrupt()
    {
        var action = Meanwhile;
        Meanwhile = null;
        action?.Invoke();
    }
}
