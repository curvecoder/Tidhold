using System.Globalization;
using System.Security.Cryptography;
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
    private readonly string _database;

    public EngineFixture(LocalNames? names = null, SyncSettings? settings = null, MemoryServer? server = null, Func<IEnumerable<string>>? mounts = null, string remoteFolder = "", IReadOnlyList<string>? files = null)
        : this(Directory.CreateTempSubdirectory("tidhold-sync-tests-"), names, settings, server ?? new MemoryServer(), database: null, mounts, remoteFolder: remoteFolder, files: files)
    {
    }

    private EngineFixture(DirectoryInfo place, LocalNames? names, SyncSettings? settings, MemoryServer server, string? database, Func<IEnumerable<string>>? mounts = null, IReadOnlyList<string>? excluded = null, string remoteFolder = "", IReadOnlyList<string>? files = null)
    {
        _place = place;
        _isCopy = database is not null;
        Server = server;
        Root = Path.Combine(_place.FullName, "files");
        Directory.CreateDirectory(Root);
        Settings = settings ?? new SyncSettings { SettleTime = TimeSpan.Zero, RestFactor = 0 };
        Names = names ?? LocalNames.Of(Settings);
        Folder = new SyncFolder(Root, Names, TimeProvider.System, mounts ?? (() => Mounts)) { Excluded = excluded ?? [], Files = files ?? [] };
        _database = database ?? Path.Combine(_place.FullName, "state", "sync.db");
        Database = new SyncDatabase(_database);
        if (database is null)
        {
            Database.StartOver(Folder.CreateIdentity(), "home");
        }

        Meter = new SyncMeter(Settings, TimeProvider.System);
        ISyncServer seen = remoteFolder.Length > 0 ? new FolderServer(Server, remoteFolder) : Server;
        var executor = new SyncExecutor(Folder, seen, Database, Settings, "PC", TimeProvider.System);
        Round = new SyncRound(Folder, Names, seen, Database, executor, Meter, Settings, TimeProvider.System, NullLogger<SyncRound>.Instance);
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

    public SyncMeter Meter { get; }

    /// <summary>Writes that both sides agreed on these entries, and that the server still holds them.</summary>
    public void Agree(IReadOnlyDictionary<string, AgreedEntry> agreed) =>
        StateFiller.Fill(_database, agreed, agreed.ToDictionary(entry => entry.Key, entry => new RemoteEntry(entry.Value.Kind, entry.Value.Tag), StringComparer.Ordinal));

    public Task<SyncResult> RunAsync(bool mayDeleteMany = false) => Round.RunAsync(mayDeleteMany ? new DeletionAnswer(DeletionChoice.DeleteToo, int.MaxValue) : null, TestContext.Current.CancellationToken);

    /// <summary>The next start of the program on the same folder, after a stop or after a cut.</summary>
    public EngineFixture Reopen(bool isCut, params string[] excluded)
    {
        var state = Path.GetDirectoryName(_database) ?? _place.FullName;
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

        return new EngineFixture(_place, Names, Settings, Server, Path.Combine(copy, "sync.db"), excluded: excluded);
    }

    /// <summary>Copies the synchronised folder with what the client keeps in it, as a backup of the computer does.</summary>
    public string BackUp()
    {
        var backup = Path.Combine(_place.FullName, "backup");
        CopyFolder(Root, backup);
        return backup;
    }

    /// <summary>Puts a backup of the synchronised folder back, without the database of the client.</summary>
    public void Restore(string backup)
    {
        Directory.Delete(Root, recursive: true);
        CopyFolder(backup, Root);
    }

    public static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var folder in Directory.EnumerateDirectories(from))
        {
            CopyFolder(folder, Path.Combine(to, Path.GetFileName(folder)));
        }

        foreach (var file in Directory.EnumerateFiles(from))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }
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
            Delete(_place.FullName);
        }
    }

    /// <summary>Deletes the synchronised folder while a runner works, as when its disk is taken away.</summary>
    public void DeleteRoot() => Delete(Root);

    // The runner reads the mark of the folder from time to time, and Windows does not delete a file being read.
    private static void Delete(string folder)
    {
        for (var attempt = 1; attempt < 50; attempt++)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
                return;
            }
            catch (IOException)
            {
                // Held for a moment: tried again, and the last try below tells what is wrong.
                Thread.Sleep(20);
            }
        }

        Directory.Delete(folder, recursive: true);
    }
}

/// <summary>A server that holds files in memory and gives a new tag to each version.</summary>
internal sealed class MemoryServer : ISyncServer
{
    private int _version;

    /// <summary>Paths written through the requests, in order. The place in it is the cursor.</summary>
    public List<string> Journal { get; } = [];

    /// <summary>A file whose download fails, or null.</summary>
    public string? Unreadable { get; set; }

    /// <summary>Times the journal was read.</summary>
    public int JournalReads { get; private set; }

    /// <summary>Lines of the journal in one answer.</summary>
    public int PageSize { get; set; } = int.MaxValue;

    /// <summary>Whether the journal tells only of the paths in <see cref="Journal"/>, as the real one does.</summary>
    public bool IsExact { get; set; }

    /// <summary>Requests that are still answered, before the server refuses them for a while.</summary>
    public int Allowed { get; set; } = int.MaxValue;

    /// <summary>Unfinished uploads the client was asked to give up, by the paths that are gone.</summary>
    public Func<string, bool> IsGivenUp { get; private set; } = _ => false;

    /// <summary>Whether the journal says the whole space is gone.</summary>
    public bool IsTopGone { get; set; }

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

    /// <summary>Renames an entry with all it holds, as someone does on the site: the files keep their tags.</summary>
    public void Rename(string from, string to)
    {
        foreach (var path in Entries.Keys.Where(path => string.Equals(path, from, StringComparison.Ordinal) || path.StartsWith(from + "/", StringComparison.Ordinal)).ToList())
        {
            Entries[to + path[from.Length..]] = Entries[path];
            Entries.Remove(path);
        }
    }

    /// <summary>What the account may do.</summary>
    public ServerAccess Access { get; set; } = new();

    public Task<ServerAccess> ReadAccessAsync(CancellationToken cancellationToken) => Task.FromResult(Access);

    /// <summary>The paths given by the listings, to know whether someone still holds them.</summary>
    public List<WeakReference> Listed { get; } = [];

    public Task<ServerListing> ReadTreeAsync(string path, Action<ServerEntry> take, CancellationToken cancellationToken)
    {
        if (Failure is { } problem)
        {
            throw new ServerUnavailableException(problem, "The request failed.");
        }

        Count();
        if (path.Length > 0 && !(Entries.TryGetValue(path, out var top) && top.Content is null))
        {
            return Task.FromResult(new ServerListing(string.Empty, IsComplete: false));
        }

        foreach (var key in Entries.Keys.Where(key => !Unlisted.Contains(key)).Where(key => path.Length == 0 || key.StartsWith(path + "/", StringComparison.Ordinal)))
        {
            // Read from the network, each path is a text of its own.
            var entry = Describe(key) with { Path = new string(key.AsSpan()) };
            Listed.Add(new WeakReference(entry.Path));
            take(entry);
        }

        AfterListing?.Invoke();
        return Task.FromResult(new ServerListing(Cursor, !IsListingCut));
    }

    /// <summary>What happens once the last entry of a listing was given.</summary>
    public Action? AfterListing { get; set; }

    // The tests change entries directly: the journal always tells that anything may have changed, then of each write.
    public Task<ServerChanges> ReadChangesAsync(string cursor, CancellationToken cancellationToken)
    {
        if (Failure is { } problem)
        {
            throw new ServerUnavailableException(problem, "The request failed.");
        }

        if (HasForgotten)
        {
            return Task.FromResult(new ServerChanges(string.Empty, Reset: true, More: false, []));
        }

        Count();
        JournalReads++;
        var start = int.Parse(cursor, CultureInfo.InvariantCulture);
        var read = Journal.Skip(start).Take(PageSize).ToList();
        var whole = new ServerEntry(string.Empty, IsTopGone ? EntryKind.Missing : EntryKind.Folder);
        IEnumerable<ServerEntry> top = IsExact ? [] : [whole];
        IReadOnlyList<ServerEntry> told = IsSilent ? [] : [.. top, .. read.Distinct(StringComparer.Ordinal).Select(Describe)];
        return Task.FromResult(new ServerChanges((start + read.Count).ToString(CultureInfo.InvariantCulture), Reset: false, More: start + read.Count < Journal.Count, told));
    }

    public Task<ServerEntry> ReadEntryAsync(string path, CancellationToken cancellationToken) => Task.FromResult(Describe(path));

    public Task<bool> CreateFolderAsync(string path, CancellationToken cancellationToken)
    {
        if (Entries.TryAdd(path, (null, string.Empty)))
        {
            Journal.Add(path);
        }

        return Task.FromResult(Entries[path].Content is null);
    }

    /// <summary>What takes the place of an upload, or null.</summary>
    public Func<Task<string?>>? Uploading { get; set; }

    public async Task<string?> UploadAsync(string path, FileInfo file, string tag, CancellationToken cancellationToken)
    {
        if (Uploading is { } instead)
        {
            return await instead();
        }

        var content = await File.ReadAllTextAsync(file.FullName, cancellationToken);
        Interrupt();
        RefuseIfLocked(tag.Length > 0 && Access.Locked.Holds(path));
        if (!Holds(path, tag))
        {
            return null;
        }

        Put(path, content);
        Journal.Add(path);
        return Entries[path].Tag;
    }

    /// <summary>Files sent to the computer.</summary>
    public int Downloads { get; set; }

    /// <summary>Whether a request reached a protected folder: the client knows better than to try.</summary>
    public bool WasRefused { get; private set; }

    private void RefuseIfLocked(bool isLocked)
    {
        WasRefused |= isLocked;
        if (isLocked)
        {
            throw new SyncException("This folder is protected.");
        }
    }

    public Task GiveUpUploadsAsync(Func<string, bool> isGone, CancellationToken cancellationToken)
    {
        IsGivenUp = isGone;
        return Task.CompletedTask;
    }

    /// <summary>Whether the server can compare a content, as those since 0.15 do.</summary>
    public bool CanCompare { get; set; }

    public async Task<string?> CompareAsync(string path, string tag, FileInfo file, CancellationToken cancellationToken) =>
        CanCompare && Holds(path, tag) && string.Equals(await File.ReadAllTextAsync(file.FullName, cancellationToken), Entries[path].Content, StringComparison.Ordinal)
            ? Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(file.FullName, cancellationToken)))
            : null;

    public async Task<ServerEntry?> DownloadAsync(string path, string tag, string target, CancellationToken cancellationToken)
    {
        if (string.Equals(path, Unreadable, StringComparison.Ordinal))
        {
            throw new SyncException("The server fails on this file.");
        }

        if (!Holds(path, tag) || Entries[path].Content is not { } content)
        {
            return null;
        }

        Downloads++;
        await File.WriteAllTextAsync(target, content, cancellationToken);
        Interrupt();
        return Describe(path);
    }

    public Task<bool> DeleteAsync(string path, string tag, CancellationToken cancellationToken)
    {
        Interrupt();
        RefuseIfLocked(Access.Locked.Keeps(path));
        if (tag.Length > 0 && !Holds(path, tag))
        {
            return Task.FromResult(false);
        }

        Journal.Add(path);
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
        RefuseIfLocked(Access.Locked.Keeps(from));
        if (!Entries.ContainsKey(from) || Entries.ContainsKey(to) || (tag.Length > 0 && !Holds(from, tag)))
        {
            return Task.FromResult(false);
        }

        Journal.AddRange([from, to]);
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

    private string Cursor => Journal.Count.ToString(CultureInfo.InvariantCulture);

    private void Count()
    {
        if (Allowed-- <= 0)
        {
            throw new ServerUnavailableException(ServerProblem.Unreachable, "Too many requests.");
        }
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
