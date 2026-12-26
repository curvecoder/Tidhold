using Microsoft.Extensions.Logging;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Link;

/// <summary>Runs the synchronisation behind the window, and stops it for what cannot be changed while it runs.</summary>
/// <param name="usual">Folders of the user, before the settings move the state.</param>
/// <param name="createHandler">Makes the connection to a server.</param>
/// <param name="toWindow">Runs an action on the thread of the window.</param>
/// <param name="loggers">Journal of the application.</param>
internal sealed partial class SyncHost(SyncPlaces usual, Func<SyncSettings, Uri, HttpMessageHandler> createHandler, Action<Action> toWindow, ILoggerFactory loggers) : ISyncHost, IAsyncDisposable
{
    private const string ProfileName = SyncProfile.DefaultName;

    private readonly ILogger<SyncHost> _logger = loggers.CreateLogger<SyncHost>();

    // One start, stop or change at a time: two quick clicks must not open the link twice.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _life = new();
    private SyncSession? _session;
    private CancellationTokenSource? _stop;
    private Task _rounds = Task.CompletedTask;

    public event EventHandler? Updated;

    public SyncProfile? Profile { get; private set; }

    public SyncStatus? Status { get; private set; }

    public LinkProblem? Problem { get; private set; }

    public string? Failure { get; private set; }

    public bool IsPaused { get; private set; }

    public IReadOnlyList<SyncChange> Changes { get; private set; } = [];

    public IReadOnlyList<string> TopFolders { get; private set; } = [];

    public SyncSettings Settings { get; private set; } = SettingsLoader.Load(usual);

    public string StateFolder => Places.Data;

    private SyncPlaces Places => usual.With(Settings);

    private ProfileLinker Linker => new(Places, Settings, server => createHandler(Settings, server), loggers);

    public SyncProgress? ReadProgress() => _session?.Meter.Read();

    /// <summary>Starts the link the user already made, if there is one.</summary>
    public Task StartAsync(CancellationToken cancellationToken) => AloneAsync(async token =>
    {
        try
        {
            Profile = await Linker.LoadAsync(ProfileName, token).ConfigureAwait(true);
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Fail(exception);
        }

        await OpenAsync().ConfigureAwait(true);
        return true;
    }, cancellationToken);

    public Task<LinkProblem?> ConnectAsync(string server, string userName, string folder, string password, CancellationToken cancellationToken) => AloneAsync(async token =>
    {
        var (link, problem) = await Linker.ConnectAsync(ProfileName, server, userName, folder, () => password, token).ConfigureAwait(true);
        if (link is not null)
        {
            Profile = link.Profile;
            IsPaused = false;
            await OpenAsync().ConfigureAwait(true);
        }

        return problem;
    }, cancellationToken);

    public Task PauseAsync() => AloneAsync(async _ =>
    {
        IsPaused = true;
        await CloseAsync().ConfigureAwait(true);
        return true;
    }, CancellationToken.None);

    public Task ResumeAsync() => AloneAsync(async _ =>
    {
        IsPaused = false;
        await OpenAsync().ConfigureAwait(true);
        return true;
    }, CancellationToken.None);

    public void Synchronise() => _session?.Runner.Signal();

    public void AgreeToDeletions(int count) => _session?.Runner.AgreeToDeletions(count);

    public Task<bool> EndConflictAsync(string path, bool keepCopy) => AloneAsync(async _ =>
    {
        if (_session is not { } session)
        {
            return false;
        }

        // The round checks the stamp of a file before it touches it: what is done here meanwhile is seen as the user's.
        var isEnded = await Task.Run(() => session.EndConflict(path, keepCopy), CancellationToken.None).ConfigureAwait(true);
        session.Runner.Signal();
        return isEnded;
    }, CancellationToken.None);

    public Task ExcludeAsync(IReadOnlyList<string> folders) => WhileClosedAsync(async token =>
    {
        await Linker.ExcludeAsync(ProfileName, folders, token).ConfigureAwait(true);
        Profile = await Linker.LoadAsync(ProfileName, token).ConfigureAwait(true);
        return true;
    }, CancellationToken.None);

    public Task<LinkProblem?> ChangePasswordAsync(string password, CancellationToken cancellationToken) =>
        WhileClosedAsync(token => Linker.ChangePasswordAsync(ProfileName, password, token), cancellationToken);

    public Task<LinkProblem?> MoveStateAsync(string folder, CancellationToken cancellationToken) => WhileClosedAsync(async token =>
    {
        try
        {
            return await StateMover.MoveAsync(Places, folder, _logger, token).ConfigureAwait(true);
        }
        finally
        {
            // Whatever happened, the link must open again where the settings now say.
            Settings = SettingsLoader.Load(usual);
        }
    }, cancellationToken);

    public Task ChooseLanguageAsync(string language) => AloneAsync(async token =>
    {
        await UserSettings.SetAsync(usual.SettingsFile, nameof(SyncSettings.Language), language, token).ConfigureAwait(true);
        Settings = SettingsLoader.Load(usual);
        return true;
    }, CancellationToken.None);

    public Task<LinkProblem?> DisconnectAsync() => WhileClosedAsync(async token =>
    {
        var (isCleared, problem) = await Linker.DisconnectAsync(ProfileName, token).ConfigureAwait(true);
        if (problem is not null)
        {
            return problem;
        }

        if (!isCleared)
        {
            LogPasswordLeft();
        }

        (Profile, Problem, Failure, Changes, TopFolders, IsPaused) = (null, null, null, [], [], false);
        return null;
    }, CancellationToken.None);

    /// <summary>
    /// Gives up the change under way, then closes the state. Left open, it would look like a power cut at the next start,
    /// and the files deleted since would come back. Awaited before the thread of the window ends, since a change goes on there.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_life.IsCancellationRequested)
        {
            return;
        }

        await _life.CancelAsync().ConfigureAwait(false);
        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        await CloseAsync().ConfigureAwait(false);
        _gate.Dispose();
        _life.Dispose();
    }

    private async Task<T> AloneAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        if (_life.IsCancellationRequested)
        {
            throw new OperationCanceledException("The application ends.");
        }

        using var either = CancellationTokenSource.CreateLinkedTokenSource(_life.Token, cancellationToken);
        await _gate.WaitAsync(either.Token).ConfigureAwait(true);
        try
        {
            return await action(either.Token).ConfigureAwait(true);
        }
        finally
        {
            _gate.Release();
            Updated?.Invoke(this, EventArgs.Empty);
        }
    }

    private Task<T> WhileClosedAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken) => AloneAsync(async token =>
    {
        await CloseAsync().ConfigureAwait(true);
        try
        {
            return await action(token).ConfigureAwait(true);
        }
        finally
        {
            await OpenAsync().ConfigureAwait(true);
        }
    }, cancellationToken);

    private void Fail(Exception exception)
    {
        LogStopped(exception);
        Failure = exception.Message;
    }

    // Opens the link. What prevents it is shown by the first page, whatever the user was doing.
    private async Task OpenAsync()
    {
        if (Profile is null || IsPaused || _session is not null || _life.IsCancellationRequested)
        {
            return;
        }

        SyncSession? session = null;
        try
        {
            (session, Problem) = await Linker.OpenAsync(ProfileName, OnStatus, _life.Token).ConfigureAwait(true);
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Fail(exception);
        }
        catch (OperationCanceledException) when (_life.IsCancellationRequested)
        {
            // The application ends before the keyring answered, and nothing was opened.
            return;
        }

        if (session is null)
        {
            return;
        }

        (_session, Failure, Changes) = (session, null, session.RecentChanges);
        session.OnChange = change => Tell(session, () => Changes = [change, .. Changes.Take(Settings.RecentChanges - 1)]);
        _stop = new CancellationTokenSource();
        _rounds = RunAsync(session, _stop.Token);

        void OnStatus(SyncStatus status)
        {
            // On the thread of the round, the only one that may read the state. Not after a failure, which may be that of the state.
            var folders = status.State is SyncState.UpToDate or SyncState.HasProblems ? session?.ReadTopFolders() : null;
            Tell(session, () =>
            {
                Status = status;
                TopFolders = folders ?? TopFolders;
            });
        }
    }

    // What a closed session still had to say is too late.
    private void Tell(SyncSession? session, Action change) => toWindow(() =>
    {
        if (session is null || !ReferenceEquals(session, _session))
        {
            return;
        }

        change();
        Updated?.Invoke(this, EventArgs.Empty);
    });

    private async Task CloseAsync()
    {
        if (_session is not { } session || _stop is not { } stop)
        {
            return;
        }

        (_session, _stop, Status) = (null, null, null);
        await stop.CancelAsync().ConfigureAwait(true);
        await _rounds.ConfigureAwait(true);
        stop.Dispose();
        session.Dispose();
    }

    private async Task RunAsync(SyncSession session, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Run(() => session.Runner.RunAsync(cancellationToken), CancellationToken.None).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The user paused or left. The files under way are taken up at the next start.
        }
        catch (Exception exception)
        {
            // Nobody waits for this task: without this, the window would go on saying that all is well.
            LogStopped(exception);
            Tell(session, () => Failure = exception.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The synchronisation stopped.")]
    private partial void LogStopped(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The keyring does not answer: the entry named Tidhold Sync may still be in it.")]
    private partial void LogPasswordLeft();
}
