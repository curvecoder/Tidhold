using Microsoft.Extensions.Logging;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Link;

/// <summary>Runs one linked folder behind the window. Its members are used on the thread of the window.</summary>
/// <param name="name">Name of the link.</param>
/// <param name="profile">What it links.</param>
/// <param name="toWindow">Runs an action on the thread of the window.</param>
/// <param name="updated">Called when anything below changed.</param>
/// <param name="logger">Journal of the application.</param>
internal sealed partial class SyncLink(string name, SyncProfile profile, Action<Action> toWindow, Action updated, ILogger logger) : ISyncLink
{
    private SyncSession? _session;
    private CancellationTokenSource? _stop;
    private Task _rounds = Task.CompletedTask;
    private IReadOnlyList<SyncChange> _changes = [];

    public string Name => name;

    public SyncProfile Profile { get; set; } = profile;

    public bool IsOpen => _session is not null;

    public SyncStatus? Status { get; private set; }

    public SyncStatus? Settled { get; private set; }

    public LinkProblem? Problem { get; private set; }

    public string? Failure { get; private set; }

    /// <summary>Whether something unexpected kept it from opening, or ended its rounds. It is worth another try.</summary>
    public bool HasFailed => !IsPaused && (_session is null || _rounds.IsCompleted) && (Failure is not null || IsPassing(Problem));

    // The keyring may answer a little later, and the other program end.
    private static bool IsPassing(LinkProblem? problem) => problem?.Kind is LinkProblemKind.PasswordUnreadable or LinkProblemKind.InUse;

    public bool IsPaused { get; set; }

    // Written by the round and read by the window, which looks at its own pace: called for each of thousands of small files,
    // it would have no time left to answer the user.
    public IReadOnlyList<SyncChange> Changes => Volatile.Read(ref _changes);

    public DateTimeOffset? WaitsUntil => _session?.Meter.WaitsUntil;

    public SyncProgress? ReadProgress() => _session?.Meter.Read();

    /// <summary>Starts a round soon.</summary>
    public void Signal() => _session?.Runner.Signal();

    public void Answer(DeletionAnswer answer) => _session?.Runner.Answer(answer);

    /// <summary>Ends a conflict. False when a file changed meanwhile, or when the link is not open.</summary>
    public async Task<bool> EndConflictAsync(string path, bool keepCopy)
    {
        if (_session is not { } session)
        {
            return false;
        }

        // The round checks the stamp of a file before it touches it: what is done here meanwhile is seen as the user's.
        var isEnded = await Task.Run(() => session.EndConflict(path, keepCopy), CancellationToken.None).ConfigureAwait(true);
        session.Runner.Signal();
        return isEnded;
    }

    /// <summary>Opens the link. What prevents it is shown by the first page, whatever the user was doing.</summary>
    public async Task OpenAsync(ProfileLinker linker, SyncSettings settings, CancellationToken cancellationToken)
    {
        if (IsPaused || _session is not null || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        SyncSession? session = null;
        try
        {
            (session, Problem) = await linker.OpenAsync(name, OnStatus, cancellationToken).ConfigureAwait(true);
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Fail(exception);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The application ends before the keyring answered, and nothing was opened.
            return;
        }

        if (session is null)
        {
            return;
        }

        (_session, Failure) = (session, null);
        Volatile.Write(ref _changes, session.RecentChanges);
        session.OnChange = change => Volatile.Write(ref _changes, [change, .. Changes.Take(settings.RecentChanges - 1)]);
        if (session.OnLeftOut is { } keep)
        {
            // The choices shown to the user follow, or saving them would undo it.
            session.OnLeftOut = async (paths, token) =>
            {
                await keep(paths, token).ConfigureAwait(false);
                Tell(session, () => Profile = Profile with { ExcludedFolders = [.. Profile.ExcludedFolders.Union(paths, StringComparer.OrdinalIgnoreCase)] });
            };
        }

        _stop = new CancellationTokenSource();
        _rounds = RunAsync(session, _stop.Token);

        void OnStatus(SyncStatus status) => Tell(session, () =>
        {
            Status = status;
            Settled = status.State == SyncState.Working ? Settled : status;
        });
    }

    public async Task CloseAsync()
    {
        if (_session is not { } session || _stop is not { } stop)
        {
            return;
        }

        (_session, _stop, Status, Settled) = (null, null, null, null);
        await stop.CancelAsync().ConfigureAwait(true);
        await _rounds.ConfigureAwait(true);
        stop.Dispose();
        session.Dispose();
    }

    private void Fail(Exception exception)
    {
        LogStopped(logger, exception, Profile.Folder);
        Failure = exception.Message;
    }

    // What a closed session still had to say is too late.
    private void Tell(SyncSession? session, Action change) => toWindow(() =>
    {
        if (session is null || !ReferenceEquals(session, _session))
        {
            return;
        }

        change();
        updated();
    });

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
            LogStopped(logger, exception, Profile.Folder);
            Tell(session, () => Failure = exception.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The synchronisation of {Folder} stopped.")]
    private static partial void LogStopped(ILogger logger, Exception exception, string folder);
}
