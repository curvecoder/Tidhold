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
        _folder = new SyncFolder(profile.Folder, names, TimeProvider.System);
        _database = new SyncDatabase(Path.Combine(stateFolder, "sync.db"));
        _server = new HttpSyncServer(handler, profile.Server, profile.UserName, password, settings, _database);
        var executor = new SyncExecutor(_folder, _server, _database, settings, profile.Computer, TimeProvider.System);
        var round = new SyncRound(_folder, names, _server, _database, executor, settings, TimeProvider.System, loggers.CreateLogger<SyncRound>());
        Runner = new SyncRunner(round, _server, _folder, settings, TimeProvider.System, onStatus, loggers.CreateLogger<SyncRunner>());
    }

    public SyncRunner Runner { get; }

    /// <summary>Opens a profile, or returns null when another program already synchronises it.</summary>
    public static SyncSession? Open(
        SyncProfile profile, string password, string stateFolder, SyncSettings settings, HttpMessageHandler handler, Action<SyncStatus> onStatus, ILoggerFactory loggers)
    {
        return Reserve(stateFolder) is { } alone ? new SyncSession(alone, profile, password, stateFolder, settings, handler, onStatus, loggers) : null;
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
            return new FileStream(Path.Combine(stateFolder, "in-use"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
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
        await _server.ReadEntryAsync(string.Empty, cancellationToken).ConfigureAwait(false);
        Directory.CreateDirectory(_folder.Root);

        // Whatever an earlier link left in the state is forgotten: agreed on with another folder, it would look deleted here.
        _database.StartOver(_folder.ReadIdentity() ?? _folder.CreateIdentity());
    }

    public void Dispose()
    {
        _server.Dispose();
        _handler.Dispose();
        _database.Dispose();
        _alone.Dispose();
    }
}
