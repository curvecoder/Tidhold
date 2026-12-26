using Microsoft.Extensions.Logging;
using Tidhold.Sync.Local;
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

    private SyncSession(FileStream alone, SyncProfile profile, string password, string stateFolder, SyncSettings settings, HttpMessageHandler handler, Action<SyncStatus> onStatus, ILoggerFactory loggers)
    {
        _alone = alone;
        _handler = handler;
        var names = LocalNames.Of(settings);
        _folder = new SyncFolder(profile.Folder, names, TimeProvider.System) { Excluded = profile.ExcludedFolders };
        _database = new SyncDatabase(Path.Combine(stateFolder, StateFiles.Database));
        RecentChanges = _database.ReadChanges();
        Meter = new SyncMeter(settings, TimeProvider.System, change =>
        {
            _database.NoteChange(change, settings.RecentChanges);
            OnChange?.Invoke(change);
        });
        _server = new HttpSyncServer(handler, profile.Server, profile.UserName, password, settings, _database, Meter);
        var executor = new SyncExecutor(_folder, _server, _database, settings, profile.Computer, TimeProvider.System);
        var round = new SyncRound(_folder, names, _server, _database, executor, Meter, settings, TimeProvider.System, loggers.CreateLogger<SyncRound>());
        Runner = new SyncRunner(round, _server, _folder, settings, TimeProvider.System, onStatus, loggers.CreateLogger<SyncRunner>());
    }

    public SyncRunner Runner { get; }

    /// <summary>Told each change as it is made, on the thread of the round.</summary>
    public Action<SyncChange>? OnChange { get; set; }

    /// <summary>How far the round under way is.</summary>
    public SyncMeter Meter { get; }

    /// <summary>The changes made before this start, the newest first.</summary>
    public IReadOnlyList<SyncChange> RecentChanges { get; }

    /// <summary>The highest folders of the server, as last read. Called between rounds, on their thread.</summary>
    public IReadOnlyList<string> ReadTopFolders() => _database.ReadTopFolders();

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
    /// folder without its name is another one, and nothing is done.
    /// </summary>
    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        var space = await _server.ReadSpaceAsync(cancellationToken).ConfigureAwait(false);
        Directory.CreateDirectory(_folder.Root);

        // Whatever an earlier link left in the state is forgotten: agreed on with another folder, it would look deleted here.
        _database.StartOver(_folder.ReadIdentity() ?? _folder.CreateIdentity(), space);
    }

    /// <summary>Whether the address and the password are right, and open the files the state is about.</summary>
    public async Task<bool> OpensSameSpaceAsync(CancellationToken cancellationToken) =>
        string.Equals(await _server.ReadSpaceAsync(cancellationToken).ConfigureAwait(false), _database.Space, StringComparison.Ordinal);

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
