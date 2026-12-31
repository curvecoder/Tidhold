using Microsoft.Extensions.Logging;
using Tidhold.Sync.Local;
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

    public IReadOnlyList<ComputerChoices> Offers { get; set; } = [];

    public DateTimeOffset? WaitsUntil => _session?.Meter.WaitsUntil;

    public DeletionAnswer? Answering { get; private set; }

    public SyncProgress? ReadProgress() => _session?.Meter.Read();

    public DeletionProgress? ReadDeletions() => _session?.Meter.ReadDeletions();

    /// <summary>Starts a round soon.</summary>
    public void Signal() => _session?.Runner.Signal();

    public void Answer(DeletionAnswer answer)
    {
        // Once its rounds ended by accident, nothing would take the answer before the link is opened again.
        if (_session is not { } session || _rounds.IsCompleted)
        {
            return;
        }

        Answering = answer;
        session.Runner.Answer(answer);
        updated();
    }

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
        if (isEnded && Settled is { } settled)
        {
            Settled = settled with { Conflicts = [.. settled.Conflicts.Where(other => !string.Equals(other, path, StringComparison.Ordinal))] };
        }

        return isEnded;
    }

    /// <summary>Ends several conflicts by keeping the same version of each. Returns those that were left.</summary>
    public async Task<IReadOnlyList<string>> EndConflictsAsync(IReadOnlyList<string> paths, bool keepCopy)
    {
        if (_session is not { } session)
        {
            return paths;
        }

        // Several copies of one file: the name tells when each was set aside, and the last one stays.
        var seen = Settled?.LastSuccess;
        var ordered = paths.OrderBy(ConflictName.MomentOf).ToList();
        var left = await Task.Run(() => ordered.FindAll(path => !TryEndConflict(session, path, keepCopy, seen)), CancellationToken.None).ConfigureAwait(true);
        session.Runner.Signal();
        if (Settled is { } settled)
        {
            Settled = settled with { Conflicts = [.. settled.Conflicts.Except(paths.Except(left, StringComparer.Ordinal), StringComparer.Ordinal)] };
        }

        return left;
    }

    private bool TryEndConflict(SyncSession session, string path, bool keepCopy, DateTimeOffset? seen)
    {
        try
        {
            return !(seen is { } moment && session.IsWrittenSince(path, moment)) && session.EndConflict(path, keepCopy);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SyncException)
        {
            // Open in a program, for instance. The others go on, and the page says how many are left.
            LogConflictLeft(logger, exception, path);
            return false;
        }
    }

    /// <summary>Gives the folder back the name this link knows, and compares everything again.</summary>
    public async Task<bool> TakeFolderBackAsync()
    {
        if (_session is not { } session || _stop is not { } stop)
        {
            return false;
        }

        // The rounds go on asking for the folder meanwhile, and the state is for one at a time.
        await stop.CancelAsync().ConfigureAwait(true);
        await _rounds.ConfigureAwait(true);
        stop.Dispose();
        try
        {
            return await Task.Run(session.TakeFolderBack, CancellationToken.None).ConfigureAwait(true);
        }
        finally
        {
            _stop = new CancellationTokenSource();
            _rounds = RunAsync(session, _stop.Token);
        }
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
            session.OnLeftOut = async (more, token) =>
            {
                await keep(more, token).ConfigureAwait(false);
                Tell(session, () => Profile = Profile.LeaveOutToo(more));
            };
        }

        _stop = new CancellationTokenSource();
        _rounds = RunAsync(session, _stop.Token);

        void OnStatus(SyncStatus status) => Tell(session, () =>
        {
            Status = status;
            if (status.State == SyncState.Working)
            {
                return;
            }

            // The round under way at the click ends without the answer: only the one that took it is done with it. Until
            // then, a lost connection must not hide the deletions the answer is about.
            ForgetSolved(linker, status);
            Answering = ReferenceEquals(status.Answered, Answering) ? null : Answering;
            Settled = Answering is null || status.Deletions > 0 ? WithKnown(status) : Settled;
        });
    }

    // Neither is told again once the user kept both versions, and none is remembered once it is gone.
    private static IEnumerable<IgnoredProblem> ToldBy(SyncStatus status) => status.Problems.Select(IgnoredProblem.Of).Concat(status.Conflicts.Select(IgnoredProblem.OfConflict));

    // A file ignored while another program held it open has gone since. The next time it is left alone, the user must know.
    private void ForgetSolved(ProfileLinker linker, SyncStatus status)
    {
        if (status.State is not (SyncState.UpToDate or SyncState.HasProblems) || Profile.Ignored.Count == 0)
        {
            return;
        }

        var current = ToldBy(status).ToHashSet();
        IgnoredProblem[] still = [.. Profile.Ignored.Where(current.Contains)];
        if (still.Length < Profile.Ignored.Count)
        {
            Profile = Profile with { Ignored = still };
            _ = KeepIgnoredAsync(linker, current);
        }
    }

    private async Task KeepIgnoredAsync(ProfileLinker linker, HashSet<IgnoredProblem> current)
    {
        try
        {
            await linker.KeepIgnoredAsync(name, current, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            // The list on the disk is only longer than it should be. The first round after the next start does it again.
            LogIgnoredKept(logger, exception, Profile.Folder);
        }
    }

    /// <summary>
    /// Shows again what the last round told before the choices changed, without what they leave out now. The next one compares
    /// everything, which may be long, and the user may have more to choose meanwhile.
    /// </summary>
    public void Recall(SyncStatus known)
    {
        if (_session is null)
        {
            return;
        }

        // The question about deletions goes with the round that asked it.
        Settled ??= known with
        {
            Problems = [.. known.Problems.Where(problem => !IsLeftOut(problem.Path, EntryKind.Unavailable))],
            Conflicts = [.. known.Conflicts.Where(path => !IsLeftOut(path, EntryKind.File))],
            Deletions = 0,
            Pending = null,
            Answered = null,
        };

        bool IsLeftOut(string path, EntryKind kind) => LeftOutEntries.IsLeftOut(Profile, path, kind);
    }

    public async Task CloseAsync()
    {
        if (_session is not { } session || _stop is not { } stop)
        {
            return;
        }

        (_session, _stop, Status, Settled, Answering) = (null, null, null, null, null);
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

    // A round that did not compare everything knows nothing of the files to check: those of the last one that did still hold.
    private SyncStatus WithKnown(SyncStatus status) => (status.State, Settled) switch
    {
        (SyncState.UpToDate or SyncState.HasProblems, _) or (_, null) => status,
        (SyncState.NeedsAgreement, { } known) => status with { Problems = known.Problems },
        (_, { } known) => status with { Problems = known.Problems, Conflicts = known.Conflicts, Locked = known.Locked },
    };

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
            Tell(session, () => (Failure, Answering) = (exception.Message, null));
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The conflict of {Path} could not be ended.")]
    private static partial void LogConflictLeft(ILogger logger, Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The files no longer to ignore in {Folder} could not be saved.")]
    private static partial void LogIgnoredKept(ILogger logger, Exception exception, string folder);

    [LoggerMessage(Level = LogLevel.Error, Message = "The synchronisation of {Folder} stopped.")]
    private static partial void LogStopped(ILogger logger, Exception exception, string folder);
}
