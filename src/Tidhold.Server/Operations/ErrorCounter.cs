using Microsoft.Extensions.Options;

namespace Tidhold.Server.Operations;

/// <summary>Counts the errors logged during the last <see cref="NotificationOptions.ErrorWindow"/> (ADR 0023).</summary>
internal sealed class ErrorCounter(TimeProvider clock, IOptions<NotificationOptions> options)
{
    private readonly Queue<DateTimeOffset> _times = new();
    private readonly Lock _lock = new();

    /// <summary>Errors in the window, up to the threshold: past it the exact number changes nothing.</summary>
    public int Count
    {
        get
        {
            lock (_lock)
            {
                DropExpired();
                return _times.Count;
            }
        }
    }

    public void Record()
    {
        lock (_lock)
        {
            _times.Enqueue(clock.GetUtcNow());
            DropExpired();

            // Bounded so a flood of errors does not grow the memory: only reaching the threshold matters.
            while (_times.Count > Math.Max(1, options.Value.ErrorThreshold))
            {
                _times.Dequeue();
            }
        }
    }

    private void DropExpired()
    {
        var start = clock.GetUtcNow() - options.Value.ErrorWindow;
        while (_times.TryPeek(out var oldest) && oldest < start)
        {
            _times.Dequeue();
        }
    }
}

/// <summary>Feeds <see cref="ErrorCounter"/> with every error the server logs, except the notifications' own.</summary>
internal sealed class ErrorCountingLoggerProvider(ErrorCounter counter) : ILoggerProvider
{
    // A channel that keeps failing must not count itself into a new alert.
    private static readonly string OwnNamespace = typeof(ErrorCountingLoggerProvider).Namespace ?? string.Empty;

    public ILogger CreateLogger(string categoryName) =>
        new ErrorCountingLogger(counter, categoryName.StartsWith(OwnNamespace, StringComparison.Ordinal));

    public void Dispose()
    {
        // Nothing is held: the counter belongs to the container.
    }

    private sealed class ErrorCountingLogger(ErrorCounter counter, bool ignored) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => !ignored && logLevel >= LogLevel.Error && logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                counter.Record();
            }
        }
    }
}
