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

    /// <summary>What waits for an answer, or null.</summary>
    public PendingDeletions? Pending { get; init; }

    /// <summary>The answer this round took, or null.</summary>
    public DeletionAnswer? Answered { get; init; }

    /// <summary>Whether the user may only receive these files.</summary>
    public bool IsReadOnly { get; init; }
}

/// <summary>
/// Runs rounds for as long as the program lives: at once when the folder or the server changes, and at regular intervals in
/// case a signal was lost.
/// </summary>
internal sealed partial class SyncRunner(
    SyncRound round, ISyncServer server, SyncFolder folder, SyncSettings settings, TimeProvider clock, Action<SyncStatus> onStatus, ILogger<SyncRunner> logger)
{
    // Rounds that follow one another at once, before the next signal is waited for: two files that never settle must not
    // keep the computer busy.
    public const int MaximumFollowingRounds = 5;

    private static readonly TimeSpan OneDay = new(1, 0, 0, 0);

    private readonly Channel<bool> _signals = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
    private DateTimeOffset? _lastSuccess;
    private DateOnly? _cleanedOn;
    private DeletionAnswer? _answer;

    // The one of the round under way, which only its thread reads.
    private DeletionAnswer? _taken;
    private FileSystemWatcher? _watcher;
    private volatile bool _isWatchLost;

    /// <summary>Starts a round soon.</summary>
    public void Signal() => _signals.Writer.TryWrite(true);

    /// <summary>What the user wants of the deletions the last status announced. The next round asks again for more.</summary>
    public void Answer(DeletionAnswer answer)
    {
        Interlocked.Exchange(ref _answer, answer);
        Signal();
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        _watcher = Watch();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var listening = ListenAsync(stop.Token);
        try
        {
            var following = 0;
            while (!cancellationToken.IsCancellationRequested)
            {
                var (wait, again) = await RunOnceAsync(cancellationToken).ConfigureAwait(false);
                following = again ? following + 1 : 0;
                WatchAgain();
                if (again && following <= MaximumFollowingRounds)
                {
                    await Task.Delay(settings.SettleTime, clock, cancellationToken).ConfigureAwait(false);
                    continue;
                }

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

    // The folder went away with its disk, or was replaced: the system no longer tells of its changes, even once it is back.
    private void WatchAgain()
    {
        if (!_isWatchLost || !Directory.Exists(folder.Root))
        {
            return;
        }

        _isWatchLost = false;
        _watcher?.Dispose();
        _watcher = Watch();
    }

    /// <summary>One round with its status. Returns how long to wait for the next one, and whether it should follow at once.</summary>
    public async Task<(TimeSpan Wait, bool Again)> RunOnceAsync(CancellationToken cancellationToken)
    {
        _taken = Interlocked.Exchange(ref _answer, null);
        Tell(new SyncStatus(SyncState.Working, [], LastSuccess: _lastSuccess));
        try
        {
            var result = await round.RunAsync(_taken, cancellationToken).ConfigureAwait(false);
            if (result.NeedsAgreement > 0)
            {
                Tell(new SyncStatus(SyncState.NeedsAgreement, [], result.NeedsAgreement, _lastSuccess) { Conflicts = result.Conflicts, Pending = result.Pending, IsReadOnly = result.IsReadOnly });
                return (settings.RoundInterval, false);
            }

            _lastSuccess = clock.GetUtcNow();
            Clean(_lastSuccess.Value);
            Tell(new SyncStatus(result.Problems.Count > 0 ? SyncState.HasProblems : SyncState.UpToDate, result.Problems, LastSuccess: _lastSuccess) { Conflicts = result.Conflicts, IsReadOnly = result.IsReadOnly });
            return (settings.RoundInterval, result.RunAgain);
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
            Tell(new SyncStatus(SyncState.FolderUnavailable, [], LastSuccess: _lastSuccess, Reason: exception.Message));
            return (settings.RetryDelay, false);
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

    private async Task WaitAsync(TimeSpan longest, CancellationToken cancellationToken)
    {
        using var limit = new CancellationTokenSource(longest, clock);
        using var both = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
        try
        {
            await _signals.Reader.ReadAsync(both.Token).ConfigureAwait(false);

            // Many files usually change together: one round takes them all.
            await Task.Delay(settings.SettleTime, clock, cancellationToken).ConfigureAwait(false);
            _signals.Reader.TryRead(out _);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Nothing signalled a change for the whole interval: a round looks anyway.
            LogNoSignal();
        }
    }

    // Signals only save time. Whatever happens to them, the rounds go on at their interval.
    private async Task ListenAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var wait = settings.RetryDelay;
            try
            {
                await server.ListenAsync(Signal, cancellationToken).ConfigureAwait(false);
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
                Signal();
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
        if (!isOnlyItsFolder && folder.IsWatched(path))
        {
            Signal();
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
