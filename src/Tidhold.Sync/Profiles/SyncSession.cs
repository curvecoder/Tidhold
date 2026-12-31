using Microsoft.Extensions.Logging;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Profiles;

/// <summary>Everything one profile needs to synchronise, built once and closed together.</summary>
internal sealed class SyncSession : IDisposable
{
    private readonly FileStream _alone;
    private readonly SyncDatabase _database;
    private readonly HttpMessageHandler _handler;
    private readonly HttpSyncServer _server;
    private readonly SyncFolder _folder;
    private readonly string _remoteFolder;
    private readonly LocalNames _names;
    private readonly SyncRound _round;
    private readonly ConflictEnding _conflicts;

    private SyncSession(FileStream alone, SyncProfile profile, string password, string stateFolder, SyncSettings settings, HttpMessageHandler handler, Action<SyncStatus> onStatus, ILoggerFactory loggers)
    {
        _alone = alone;
        _handler = handler;
        var names = _names = LocalNames.Of(settings);
        _folder = new SyncFolder(profile.Folder, names, TimeProvider.System) { Excluded = profile.ExcludedFolders, Filters = profile.Filters, Files = profile.Files };
        _conflicts = new ConflictEnding(_folder, loggers.CreateLogger<ConflictEnding>());
        _remoteFolder = profile.RemoteFolder;
        _database = new SyncDatabase(Path.Combine(stateFolder, StateFiles.Database));
        RecentChanges = _database.ReadChanges();
        Meter = new SyncMeter(settings, TimeProvider.System, change =>
        {
            _database.NoteChange(change, settings.RecentChanges);
            OnChange?.Invoke(change);
        });
        _server = new HttpSyncServer(handler, profile.Server, profile.UserName, password, settings, _database, Meter) { Share = profile.Share };
        ISyncServer seen = _remoteFolder.Length > 0 ? new FolderServer(_server, _remoteFolder) : _server;
        var executor = new SyncExecutor(_folder, seen, _database, settings, profile.Computer, TimeProvider.System);
        _round = new SyncRound(_folder, names, seen, _database, executor, Meter, settings, TimeProvider.System, loggers.CreateLogger<SyncRound>());
        Runner = new SyncRunner(_round, seen, _folder, settings, TimeProvider.System, onStatus, loggers.CreateLogger<SyncRunner>());
    }

    public SyncRunner Runner { get; }

    /// <summary>Told each change as it is made, on the thread of the round.</summary>
    public Action<SyncChange>? OnChange { get; set; }

    /// <summary>Told what is left out from now on, because a folder above one that was has a new name.</summary>
    public Func<LeftOutChoices, CancellationToken, Task>? OnLeftOut
    {
        get => _round.OnLeftOut;
        set => _round.OnLeftOut = value;
    }

    /// <summary>How far the round under way is.</summary>
    public SyncMeter Meter { get; }

    /// <summary>The changes made before this start, the newest first.</summary>
    public IReadOnlyList<SyncChange> RecentChanges { get; }

    /// <summary>Opens a profile, or returns null when another program already synchronises it.</summary>
    public static SyncSession? Open(
        SyncProfile profile, string password, string stateFolder, SyncSettings settings, HttpMessageHandler handler, Action<SyncStatus> onStatus, ILoggerFactory loggers)
    {
        if (Reserve(stateFolder) is not { } alone)
        {
            handler.Dispose();
            return null;
        }

        try
        {
            return new SyncSession(alone, profile, password, stateFolder, settings, handler, onStatus, loggers);
        }
        catch
        {
            // A damaged state: kept reserved, it could not even be forgotten.
            handler.Dispose();
            alone.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Keeps the state of a profile for one program at a time, or returns null when another one has it. Two programs on one
    /// folder would each take the changes of the other for the user's. The system releases it however the program ends.
    /// </summary>
    public static FileStream? Reserve(string stateFolder)
    {
        PasswordStore.CreateOwnerOnlyFolder(stateFolder);
        try
        {
            return new FileStream(Path.Combine(stateFolder, StateFiles.Reservation), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            // Held by the other program.
            return null;
        }
    }

    /// <summary>
    /// Tries the address and the password, then names the folder. Called once, when the user makes the profile: later, a
    /// folder without its name is another one, and nothing is done. False when a file has the name of the folder in Tidhold.
    /// </summary>
    /// <param name="keep">Keeps the password, once the server took it and before the state is about the new folder.</param>
    /// <param name="first">Who is right about the files the folder already holds.</param>
    /// <param name="cancellationToken">Gives up the attempt.</param>
    public async Task<bool> ConnectAsync(Func<CancellationToken, Task> keep, FirstComparison first, CancellationToken cancellationToken)
    {
        var space = await ReadSpaceAsync(cancellationToken).ConfigureAwait(false);
        for (var end = 0; end < _remoteFolder.Length;)
        {
            end = _remoteFolder.IndexOf('/', end + 1) is > 0 and var next ? next : _remoteFolder.Length;
            if (_server.Share is not null && (await _server.ReadEntryAsync(_remoteFolder[..end], cancellationToken).ConfigureAwait(false)).Kind == EntryKind.Folder)
            {
                // Asked to make it, a share that is read-only would refuse although it is there.
                continue;
            }

            if (!await _server.CreateFolderAsync(_remoteFolder[..end], cancellationToken).ConfigureAwait(false))
            {
                return false;
            }
        }

        Directory.CreateDirectory(_folder.Root);

        await keep(cancellationToken).ConfigureAwait(false);

        // Whatever an earlier link left in the state is forgotten: agreed on with another folder, it would look deleted here.
        _database.StartOver(_folder.ReadIdentity() ?? _folder.CreateIdentity(), space, first);
        return true;
    }

    /// <summary>Whether the address and the password are right, and open the files the state is about.</summary>
    public async Task<bool> OpensSameSpaceAsync(CancellationToken cancellationToken) =>
        string.Equals(await ReadSpaceAsync(cancellationToken).ConfigureAwait(false), _database.Space, StringComparison.Ordinal);

    /// <summary>Whether the folder is the one the state is about, moved to another place.</summary>
    public bool IsSameFolder() => _database.FolderIdentity is { } identity && string.Equals(_folder.ReadIdentity(), identity, StringComparison.Ordinal);

    /// <summary>
    /// Takes the folder as it is in its new place. What a move left behind is not deleted by the user: it comes back from the
    /// server. What is deleted from now on is.
    /// </summary>
    public async Task SettleAsync(CancellationToken cancellationToken)
    {
        var local = await Task.Run(() => LocalScanner.Scan(_folder, _names, _folder.ReadOtherDisks(), cancellationToken), cancellationToken).ConfigureAwait(false);
        _database.KeepAgreedOnlyWhereHeld(local);
    }

    /// <summary>Forgets what was agreed on for paths that are left out.</summary>
    /// <param name="leftOut">Paths left out.</param>
    /// <param name="filters">Patterns of what is left out.</param>
    public void ForgetLeftOut(IReadOnlyList<string> leftOut, IReadOnlyList<ExclusionFilter> filters) => ForgetLeftOut(_database, leftOut, filters);

    /// <summary>Forgets the same in a state no session has.</summary>
    /// <param name="database">The state.</param>
    /// <param name="leftOut">Paths left out.</param>
    /// <param name="filters">Patterns of what is left out.</param>
    public static void ForgetLeftOut(SyncDatabase database, IReadOnlyList<string> leftOut, IReadOnlyList<ExclusionFilter> filters) =>
        database.ForgetAgreed((path, entry) => SyncFolder.IsLeftOut(leftOut, path) || ExclusionFilter.Any(filters, path, entry.Kind));

    /// <summary>
    /// Gives the folder back the name this link knows, after a copy put that of another computer in its place. What the copy
    /// changed or left out is compared again, and nothing is deleted for it. False when the folder needs none of this.
    /// </summary>
    public bool TakeFolderBack()
    {
        if (_database.FolderIdentity is not { } identity || _folder.ReadIdentity() is null || IsSameFolder())
        {
            return false;
        }

        // Noted first: a stop between the two leaves a doubt about a folder that is still refused.
        _database.NoteCut();
        _folder.WriteIdentity(identity);
        return true;
    }

    // The folder of Tidhold counts too: the same files seen from another one have other paths.
    private async Task<string> ReadSpaceAsync(CancellationToken cancellationToken)
    {
        var space = await _server.ReadSpaceAsync(cancellationToken).ConfigureAwait(false);
        return _remoteFolder.Length > 0 ? $"{space}/{_remoteFolder}" : space;
    }

    /// <summary>Ends several conflicts in the same way, and returns those that were left.</summary>
    public IReadOnlyList<string> EndConflicts(IReadOnlyList<string> paths, bool keepCopy, IReadOnlyDictionary<string, string> seen) => _conflicts.End(paths, keepCopy, seen);

    /// <summary>Ends a conflict as the user chose. False when a file changed meanwhile.</summary>
    public bool EndConflict(string path, bool keepCopy) => _folder.EndConflict(path, keepCopy);

    public void Dispose()
    {
        _server.Dispose();
        _handler.Dispose();
        _database.Dispose();
        _alone.Dispose();
    }
}
