using System.Threading.Channels;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;

namespace Tidhold.Sync.Rounds;

/// <summary>What the synchronisation is doing.</summary>
internal enum SyncState
{
    Starting,
    Working,
    UpToDate,

    /// <summary>Entries were left alone. The rest is up to date.</summary>
    HasProblems,

    /// <summary>The network, the server or its disk does not answer. It is tried again.</summary>
    Offline,

    /// <summary>The app password is refused. Only the user can go on.</summary>
    SignInRefused,

    /// <summary>The folder is not there or is another one. Nothing is done until it is back.</summary>
    FolderUnavailable,

    /// <summary>The folder has the name another computer gave it, as after a copy of the whole folder. Only the user can go on.</summary>
    FolderOfAnother,

    /// <summary>Many deletions wait for the user's answer.</summary>
    NeedsAgreement,

    /// <summary>The folder of Tidhold that goes with this one is gone. Nothing is done until it is back or the link changes.</summary>
    FolderGone,

    /// <summary>What the link follows is no longer shared with the user. Nothing is done until it is again.</summary>
    ShareGone,
}

/// <summary>What the user is shown.</summary>
/// <param name="State">What the synchronisation is doing.</param>
/// <param name="Problems">Entries left alone.</param>
/// <param name="Deletions">Deletions that wait for an answer.</param>
/// <param name="LastSuccess">End of the last round that reached the server.</param>
/// <param name="Reason">Why it stopped, in the words of the server or of the system.</param>
internal sealed record SyncStatus(SyncState State, IReadOnlyList<SyncProblem> Problems, int Deletions = 0, DateTimeOffset? LastSuccess = null, string? Reason = null)
{
    /// <summary>Files kept twice because both sides changed them.</summary>
    public IReadOnlyList<string> Conflicts { get; init; } = [];

    /// <summary>What the files of each of them were when this was told.</summary>
    public IReadOnlyDictionary<string, string> ConflictStamps { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>The folders whose files the server lets no one change for now.</summary>
    public LockedFolders Locked { get; init; } = LockedFolders.None;

    /// <summary>What waits for an answer, or null.</summary>
    public PendingDeletions? Pending { get; init; }

    /// <summary>The answer this round took, or null.</summary>
    public DeletionAnswer? Answered { get; init; }

    /// <summary>Whether the user may only receive these files.</summary>
    public bool IsReadOnly { get; init; }
}

/// <summary>
/// Runs rounds for as long as the program lives: soon after the folder or the server changes, and at regular intervals in case
/// a signal was lost. What changed is sent and received at once (ADR 0073). Both sides are compared whole only when it is
/// needed, and less often for a large folder or one that changes all the time (ADR 0071).
/// </summary>
internal sealed partial class SyncRunner(
    SyncRound round, ISyncServer server, SyncFolder folder, SyncSettings settings, TimeProvider clock, Action<SyncStatus> onStatus, ILogger<SyncRunner> logger)
{
    // Rounds that follow one another at once, before the next signal is waited for: two files that never settle must not
    // keep the computer busy.
    public const int MaximumFollowingRounds = 5;

    private static readonly TimeSpan OneDay = new(1, 0, 0, 0);

    // The largest one Windows allows on a network disk. Once it overflows, the whole folder has to be read.
    private const int WatchBufferBytes = 64 * 1024;

    // What the user asks for, and what the folder or the server tells.
    private readonly Channel<bool> _requests = CreateSignal();
    private readonly Channel<bool> _signals = CreateSignal();
    private readonly RoundRest _rest = new(settings, settings.MaximumRest, clock);
    private readonly RoundRest _directRest = new(settings, settings.MaximumDirectRest, clock);
    private readonly long _start = clock.GetTimestamp();

    // On the time since the start. The first round and the one after a failure do not wait for a reason to compare.
    private bool _isWholeAsked = true;
    private TimeSpan? _compareAt;
    private TimeSpan _intervalEnd;

    // When a file that was held back may go, from the end of the round on.
    private TimeSpan? _later;
    private int _following;
    private DateTimeOffset? _lastSuccess;
    private DateOnly? _cleanedOn;
    private DeletionAnswer? _answer;

    // The one of the round under way, which only its thread reads.
    private DeletionAnswer? _taken;
    private FileSystemWatcher? _watcher;
    private volatile bool _isWatchLost;

    // An answer is awaited, or the server or the folder cannot be used: a change is no reason to try again.
    private bool _isDeaf;

    // Whether the last round found the folder itself, and not the empty place of a disk that is away.
    private bool _isFolderThere;

    /// <summary>Starts a round soon, which reads the whole folder: the user asks for it when something seems missing.</summary>
    public void Signal()
    {
        round.Changes.NoteAll();
        _requests.Writer.TryWrite(true);
    }

    /// <summary>What the user wants of the deletions the last status announced. The next round asks again for more.</summary>
    public void Answer(DeletionAnswer answer)
    {
        Interlocked.Exchange(ref _answer, answer);
        _requests.Writer.TryWrite(true);
    }

    private static Channel<bool> CreateSignal() => Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    private void SignalChange() => _signals.Writer.TryWrite(true);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        BeginWatch();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var listening = ListenAsync(stop.Token);
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var (wait, _) = await RunOnceAsync(NextScope(), cancellationToken).ConfigureAwait(false);
                WatchAgain();
                await WaitAsync(wait, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            await listening.ConfigureAwait(false);
            _watcher?.Dispose();
        }
    }

    private TimeSpan Now => clock.GetElapsedTime(_start);

    private RoundScope NextScope()
    {
        var isWhole = _isWholeAsked || Now >= _intervalEnd || Now >= _compareAt;
        _isWholeAsked = false;
        return isWhole ? RoundScope.Complete : RoundScope.Direct;
    }

    // Decides when the next round comes, and returns how long to wait for it if nothing happens before.
    private TimeSpan Schedule(SyncResult result, RoundScope scope)
    {
        _directRest.Begin(result.Comparing);
        if (result.IsCompared)
        {
            _rest.Begin(result.Comparing);
            _following = result.RunAgain ? _following + 1 : 0;
        }

        if (scope == RoundScope.Complete)
        {
            (_intervalEnd, _compareAt) = (Now + settings.RoundInterval, null);
        }

        if (result.RunAgain && result.IsCompared && _following <= MaximumFollowingRounds)
        {
            // The user who has just answered waits to see it done.
            _compareAt = Now + (_taken is null ? _rest.Next(isWoken: false) : settings.SettleTime);
        }
        else if (result.NeedsComparison)
        {
            _compareAt ??= Now + _rest.Next(isWoken: true);
        }

        _later = result.Later;
        return Earliest(_intervalEnd, _compareAt) - Now;
    }

    private static TimeSpan Earliest(TimeSpan one, TimeSpan? other) => other is { } time && time < one ? time : one;

    // The folder went away with its disk, or was replaced: the system no longer tells of its changes, even once it is back.
    private void WatchAgain()
    {
        if (!_isWatchLost || !_isFolderThere)
        {
            return;
        }

        _isWatchLost = false;
        BeginWatch();
    }

    // Trusted only once it is in place: what changed before is not told.
    private void BeginWatch()
    {
        _watcher?.Dispose();
        round.Changes.EndWatch();
        _watcher = Watch();
        if (_watcher is not null && folder.CanBeWatched)
        {
            round.Changes.BeginWatch();
        }
    }

    /// <summary>One whole round with its status. Returns how long to wait for the next one, and whether it should follow at once.</summary>
    public Task<(TimeSpan Wait, bool Again)> RunOnceAsync(CancellationToken cancellationToken) => RunOnceAsync(RoundScope.Complete, cancellationToken);

    // The user may have settled some since the round read the folder: what is no longer there is not told again.
    private SyncStatus WithConflicts(SyncStatus status, SyncResult result)
    {
        var ending = new ConflictEnding(folder, logger);
        IReadOnlyList<string> conflicts = [.. result.Conflicts.Where(path => !ending.IsGone(path))];
        return status with { Conflicts = conflicts, ConflictStamps = ending.ReadStamps(conflicts), IsReadOnly = result.IsReadOnly, Locked = result.Locked };
    }

    private async Task<(TimeSpan Wait, bool Again)> RunOnceAsync(RoundScope scope, CancellationToken cancellationToken)
    {
        _taken = Interlocked.Exchange(ref _answer, null);
        TellWork(scope);
        try
        {
            // Until the round succeeds.
            (_isDeaf, _isWholeAsked, _isFolderThere) = (true, true, false);
            var result = await round.RunAsync(_taken, scope, cancellationToken).ConfigureAwait(false);
            (_isDeaf, _isWholeAsked, _isFolderThere) = (result.NeedsAgreement > 0, false, true);
            var wait = Schedule(result, scope);
            if (result.NeedsAgreement > 0)
            {
                Tell(WithConflicts(new SyncStatus(SyncState.NeedsAgreement, [], result.NeedsAgreement, _lastSuccess) { Pending = result.Pending }, result));
                return (wait, false);
            }

            _lastSuccess = clock.GetUtcNow();
            Clean(_lastSuccess.Value);
            Tell(WithConflicts(new SyncStatus(result.Problems.Count > 0 ? SyncState.HasProblems : SyncState.UpToDate, result.Problems, LastSuccess: _lastSuccess), result));
            return (wait, result.RunAgain);
        }
        catch (ServerUnavailableException exception)
        {
            LogServerUnavailable(exception, exception.Problem);
            var state = exception.Problem switch
            {
                ServerProblem.SignInRefused => SyncState.SignInRefused,
                ServerProblem.FolderGone => SyncState.FolderGone,
                ServerProblem.ShareGone => SyncState.ShareGone,
                _ => SyncState.Offline,
            };
            if (state == SyncState.Offline)
            {
                KeepAnswer();
            }

            Tell(new SyncStatus(state, [], LastSuccess: _lastSuccess, Reason: exception.Message));

            // A refused password is not tried every few seconds: the server would take it for an attack and block the address.
            return (state == SyncState.SignInRefused ? settings.RoundInterval : WaitOf(exception), false);
        }
        catch (SyncException exception)
        {
            // Refused before any entry was looked at, as by a server that fails on its listing.
            LogServerUnavailable(exception, ServerProblem.Unreachable);
            KeepAnswer();
            Tell(new SyncStatus(SyncState.Offline, [], LastSuccess: _lastSuccess, Reason: exception.Message));
            return (settings.RetryDelay, false);
        }
        catch (Exception exception) when (exception is FolderUnavailableException or SqliteException or IOException or UnauthorizedAccessException)
        {
            LogFolderUnavailable(exception);

            // Noted here rather than looked up afterwards: the folder may be back by then, and Linux says nothing when the
            // watched folder itself goes.
            _isWatchLost |= exception is FolderUnavailableException or DirectoryNotFoundException;
            var state = exception is FolderUnavailableException { IsOfAnother: true } ? SyncState.FolderOfAnother : SyncState.FolderUnavailable;
            Tell(new SyncStatus(state, [], LastSuccess: _lastSuccess, Reason: exception.Message));
            return (settings.RetryDelay, false);
        }
    }

    // Most of the direct rounds find nothing to do, and would only make the window blink.
    private void TellWork(RoundScope scope)
    {
        void Work() => Tell(new SyncStatus(SyncState.Working, [], LastSuccess: _lastSuccess));
        round.OnWork = scope == RoundScope.Complete ? null : Work;
        if (scope == RoundScope.Complete)
        {
            Work();
        }
    }

    // With the answer, so that the window knows when it was taken and when the round is done with it.
    private void Tell(SyncStatus status) => onStatus(status with { Answered = _taken });

    // The user need not answer again because the connection was lost. A newer answer wins, and an answer is only good for the
    // deletions it was given for.
    private void KeepAnswer()
    {
        if (_taken is { } kept)
        {
            Interlocked.CompareExchange(ref _answer, kept, null);
            _taken = null;
        }
    }

    // What the server asks for, up to an interval: a wrong value must not stop the synchronisation for days.
    private TimeSpan WaitOf(ServerUnavailableException exception)
    {
        if (exception.RetryAfter is not { } asked || asked <= TimeSpan.Zero)
        {
            return settings.RetryDelay;
        }

        return asked < settings.RoundInterval ? asked : settings.RoundInterval;
    }

    // Once a day, after a round that reached the server, and only if both clocks agree: a computer whose clock is years
    // ahead would empty its whole trash.
    private void Clean(DateTimeOffset now)
    {
        if (server.Date is not { } date || (now - date).Duration() > OneDay || _cleanedOn == folder.Today)
        {
            return;
        }

        _cleanedOn = folder.Today;
        foreach (var kept in folder.Clean(settings.TrashDays))
        {
            LogKeptInTrash(kept);
        }
    }

    private Task SettleAsync(CancellationToken cancellationToken) => Task.Delay(_later ?? Timeout.InfiniteTimeSpan, clock, cancellationToken);

    private async Task WaitAsync(TimeSpan longest, CancellationToken cancellationToken)
    {
        using var limit = new CancellationTokenSource(longest > TimeSpan.Zero ? longest : TimeSpan.Zero, clock);
        using var both = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
        try
        {
            var request = _requests.Reader.WaitToReadAsync(both.Token).AsTask();

            // Nothing is changed on either side until the user answers: comparing again at each change would be for nothing.
            if (!_isDeaf && await Task.WhenAny(request, _signals.Reader.WaitToReadAsync(both.Token).AsTask(), SettleAsync(both.Token)).ConfigureAwait(false) != request)
            {
                // Many files usually change together: one round takes them all. While they keep coming, one always settles
                // soon: the rest between two rounds counts for them too.
                await Task.WhenAny(request, Task.Delay(_directRest.Next(isWoken: true), clock, both.Token)).ConfigureAwait(false);
            }
            else
            {
                await request.ConfigureAwait(false);
                await Task.Delay(settings.SettleTime, clock, cancellationToken).ConfigureAwait(false);
            }

            both.Token.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Nothing signalled a change for the whole interval: a round looks anyway.
            LogNoSignal();
        }
        finally
        {
            // What still waits for the other signal must not stay behind.
            await both.CancelAsync().ConfigureAwait(false);
        }

        // Before the round, so that what happens during it calls for another one.
        _isWholeAsked |= _requests.Reader.TryRead(out _);
        _signals.Reader.TryRead(out _);
    }

    // Signals only save time. Whatever happens to them, the rounds go on at their interval.
    private async Task ListenAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var wait = settings.RetryDelay;
            try
            {
                await server.ListenAsync(SignalChange, cancellationToken).ConfigureAwait(false);
                wait = TimeSpan.Zero;
            }
            catch (ServerUnavailableException exception)
            {
                LogStreamEnded(exception);
                wait = exception.Problem == ServerProblem.SignInRefused ? settings.RoundInterval : WaitOf(exception);
            }
            catch (Exception exception) when (exception is IOException or SyncException)
            {
                LogStreamEnded(exception);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The program stops, and the stream with it.
                return;
            }

            // At least a second, so that a server that ends each stream at once is not asked without pause.
            await Task.Delay(wait > settings.SettleTime ? wait : settings.SettleTime, clock, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private FileSystemWatcher? Watch()
    {
        try
        {
            var watcher = new FileSystemWatcher(folder.Root)
            {
                IncludeSubdirectories = folder.Files.Count == 0,
                InternalBufferSize = WatchBufferBytes,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            watcher.Changed += (_, change) => SignalUnlessLeftAlone(change.Name, isWriting: true);
            watcher.Created += (_, change) => SignalUnlessLeftAlone(change.Name);
            watcher.Deleted += (_, change) => SignalUnlessLeftAlone(change.Name);
            watcher.Renamed += (_, change) =>
            {
                // It may leave the synchronisation by its new name, or enter it.
                SignalUnlessLeftAlone(change.OldName);
                SignalUnlessLeftAlone(change.Name);
            };

            // Its buffer overflowed: something changed, and a round reads the whole folder anyway. Any other error ends it.
            watcher.Error += (_, error) =>
            {
                _isWatchLost |= error.GetException() is not InternalBufferOverflowException;
                round.Changes.NoteAll();
                SignalChange();
            };
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception exception) when (exception is IOException or ArgumentException)
        {
            // Linux limits the folders one user may watch, and a network disk may not be watched at all. The intervals remain.
            // A folder that is not there, on a disk to plug in, is worth another try once it is.
            _isWatchLost = !Directory.Exists(folder.Root);
            LogNotWatched(exception, folder.Root);
            return null;
        }
    }

    // Neither its own folder, nor the one of another link inside this one, nor what the user leaves out: a program that writes
    // there all day must not have both sides compared again and again.
    private void SignalUnlessLeftAlone(string? name, bool isWriting = false)
    {
        var path = (name ?? string.Empty).Replace(Path.DirectorySeparatorChar, '/');

        // A folder is written to when something in it is, which is told as well.
        var isOnlyItsFolder = isWriting && Directory.Exists(Path.Combine(folder.Root, path));
        if (isOnlyItsFolder)
        {
            return;
        }

        if (folder.IsNoted(path))
        {
            round.Changes.Note(path);
        }

        if (folder.IsWatched(path))
        {
            SignalChange();
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The server cannot be used now: {Problem}.")]
    private partial void LogServerUnavailable(Exception exception, ServerProblem problem);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Folder} is past its time in the trash, but holds a file still in use or that cannot be deleted. It is kept.")]
    private partial void LogKeptInTrash(string folder);

    [LoggerMessage(Level = LogLevel.Error, Message = "The folder cannot be synchronised.")]
    private partial void LogFolderUnavailable(Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Nothing changed during the interval.")]
    private partial void LogNoSignal();

    [LoggerMessage(Level = LogLevel.Debug, Message = "The stream of signals ended.")]
    private partial void LogStreamEnded(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Changes in {Folder} are not signalled by the system. They are found at each interval.")]
    private partial void LogNotWatched(Exception exception, string folder);
}
