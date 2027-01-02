using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;

namespace Tidhold.Sync.Rounds;

/// <summary>
/// Follows a round while it runs. The round writes in it, and a window or a command reads it from another thread as often as
/// it likes.
/// </summary>
/// <param name="settings">Gives the time over which the speed is measured.</param>
/// <param name="clock">Clock of the speed and of the changes.</param>
/// <param name="onChange">Told each change, on the thread of the round.</param>
internal sealed class SyncMeter(SyncSettings settings, TimeProvider clock, Action<SyncChange>? onChange = null) : ITransferMeter
{
    // A speed that doubles from one half of the window to the other says nothing of the time left.
    private const double SteadyRatio = 2;

    private readonly Lock _lock = new();
    private readonly Queue<(DateTimeOffset At, long Moved)> _samples = new();
    private bool _isRunning;
    private (int Files, long Bytes) _total;
    private (int Files, long Bytes) _done;
    private (int Done, int Total) _deletions;
    private (int Done, int Total) _compared;
    // What is compared now, until its first bytes come.
    private SyncOperation? _comparing;
    private (string Path, bool IsUpload, long Done, long Size) _current = (string.Empty, false, 0, 0);
    private long _moved;
    private DateTimeOffset _waitsUntil;

    /// <summary>When the synchronisation goes on, if the server asked it to wait. Null otherwise.</summary>
    public DateTimeOffset? WaitsUntil
    {
        get
        {
            lock (_lock)
            {
                return _waitsUntil > clock.GetUtcNow() ? _waitsUntil : null;
            }
        }
    }

    public Task WaitAsync(TimeSpan time, CancellationToken cancellationToken)
    {
        var end = clock.GetUtcNow() + time;
        lock (_lock)
        {
            _waitsUntil = end > _waitsUntil ? end : _waitsUntil;
        }

        return Task.Delay(time, clock, cancellationToken);
    }

    public void Begin(IReadOnlyCollection<SyncOperation> plan)
    {
        lock (_lock)
        {
            var transfers = plan.Where(IsTransfer).ToList();
            _total = (transfers.Count, transfers.Sum(SizeOf));
            _done = default;
            _deletions = (0, plan.Count(SyncPlanner.IsDeletion));
            _compared = (0, plan.Count(IsComparison));
            _current = (string.Empty, false, 0, 0);
            _moved = 0;
            _samples.Clear();
            _isRunning = true;
        }
    }

    public void Start(SyncOperation operation)
    {
        lock (_lock)
        {
            _current = IsTransfer(operation) ? (operation.Path, operation.Action == SyncAction.Upload, 0, SizeOf(operation)) : (string.Empty, false, 0, 0);
            _comparing = IsComparison(operation) ? operation : null;
        }
    }

    /// <summary>Notes the end of an operation. One that failed counts as done: the next round has its own count.</summary>
    public void Finish(SyncOperation operation, bool succeeded)
    {
        lock (_lock)
        {
            _compared.Done += IsComparison(operation) ? 1 : 0;
            if (IsTransfer(operation) || (IsComparison(operation) && _comparing is null))
            {
                _done = (_done.Files + 1, _done.Bytes + SizeOf(operation));
            }

            _deletions.Done += SyncPlanner.IsDeletion(operation) ? 1 : 0;

            _current = (string.Empty, false, 0, 0);
            _comparing = null;
        }

        if (succeeded && operation.Action is not (SyncAction.Agree or SyncAction.Forget or SyncAction.Reconcile))
        {
            onChange?.Invoke(new SyncChange(operation.Action, operation.Path, operation.From, clock.GetUtcNow()));
        }
    }

    public void End()
    {
        lock (_lock)
        {
            _isRunning = false;
        }
    }

    public void Add(long bytes)
    {
        lock (_lock)
        {
            CountAsReceived();
            _moved += bytes;
            _samples.Enqueue((clock.GetUtcNow(), _moved));
            DropOldSamples();
            Advance(bytes);
        }
    }

    public void Skip(long bytes)
    {
        lock (_lock)
        {
            Advance(bytes);
        }
    }

    /// <summary>Where the round is, or null when nothing is copied, compared or deleted.</summary>
    public SyncProgress? Read()
    {
        lock (_lock)
        {
            if (!_isRunning || _total.Files + _compared.Total + _deletions.Total == 0)
            {
                return null;
            }

            DropOldSamples();
            var bytes = _done.Bytes + _current.Done;
            var (speed, isSteady) = ReadSpeed();
            var isKnown = isSteady && speed >= 1 && _compared.Done == _compared.Total;
            TimeSpan? remaining = isKnown ? new TimeSpan((long)((_total.Bytes - bytes) / speed * TimeSpan.TicksPerSecond)) : null;
            return new SyncProgress(_done.Files, _total.Files, bytes, _total.Bytes, _current.Path, _current.IsUpload, _current.Done, _current.Size, (long)speed, remaining)
            {
                ComparedDone = _compared.Done,
                ComparedTotal = _compared.Total,
                DeletedDone = _deletions.Done,
                DeletedTotal = _deletions.Total,
            };
        }
    }

    /// <summary>How far the deletions are, or null when the round has none.</summary>
    public DeletionProgress? ReadDeletions()
    {
        lock (_lock)
        {
            return _isRunning && _deletions.Total > 0 ? new DeletionProgress(_deletions.Done, _deletions.Total) : null;
        }
    }

    // The file proves different, or cannot be compared from afar: it is received like any other.
    private void CountAsReceived()
    {
        if (_comparing is { } operation)
        {
            _total = (_total.Files + 1, _total.Bytes + SizeOf(operation));
            _current = (operation.Path, false, 0, SizeOf(operation));
            _comparing = null;
        }
    }

    // A file sent again after an error on the way must not count more than its length.
    private void Advance(long bytes) => _current.Done = Math.Min(_current.Size, _current.Done + bytes);

    private void DropOldSamples()
    {
        var oldest = clock.GetUtcNow() - settings.SpeedWindow;
        while (_samples.TryPeek(out var sample) && sample.At < oldest)
        {
            _samples.Dequeue();
        }
    }

    private (double Speed, bool IsSteady) ReadSpeed()
    {
        if (!_samples.TryPeek(out var first))
        {
            return (0, false);
        }

        var now = clock.GetUtcNow();
        var length = now - first.At;
        if (length <= TimeSpan.Zero)
        {
            return (0, false);
        }

        var speed = (_moved - first.Moved) / length.TotalSeconds;
        var middle = _samples.TakeWhile(sample => sample.At <= first.At + (length / 2)).Last().Moved;
        var (before, after) = (middle - first.Moved, _moved - middle);
        var isSteady = length >= settings.SpeedWindow / 2 && Math.Max(before, after) <= Math.Min(before, after) * SteadyRatio;
        return (speed, isSteady);
    }

    private static bool IsTransfer(SyncOperation operation) => operation.Action is SyncAction.Upload or SyncAction.Download or SyncAction.Restore;

    private static bool IsComparison(SyncOperation operation) => operation.Action == SyncAction.Reconcile;

    // What is planned to be sent has its length in its stamp, and what is fetched has it in its tag.
    private static long SizeOf(SyncOperation operation) =>
        operation.Action == SyncAction.Upload ? SyncFolder.LengthOf(operation.Stamp) : ServerTag.Parse(operation.Tag)?.Length ?? 0;
}
