using System.Globalization;
using Microsoft.Extensions.Logging;

namespace Tidhold.Sync.Desktop.Desk;

/// <summary>Writes the warnings and the errors of the application to a file, which starts again once it is long enough.</summary>
/// <param name="file">Full path of the file.</param>
/// <param name="maximumBytes">Length from which another one is started. The one before is kept.</param>
/// <param name="clock">Clock of the lines.</param>
internal sealed class JournalFile(string file, long maximumBytes, TimeProvider clock) : ILoggerProvider
{
    private readonly Lock _alone = new();

    public ILogger CreateLogger(string categoryName) => new Journal(this, categoryName);

    public void Dispose()
    {
        // Each line is written and closed on its own: nothing stays open.
    }

    private void Write(string line)
    {
        lock (_alone)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file) ?? string.Empty);
                if (new FileInfo(file) is { Exists: true } current && current.Length >= maximumBytes)
                {
                    File.Move(file, Path.ChangeExtension(file, ".1" + Path.GetExtension(file)), overwrite: true);
                }

                File.AppendAllText(file, line);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A full disk is often what there is to tell. Losing the line must not stop the synchronisation.
            }
        }
    }

    private sealed class Journal(JournalFile journal, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel is >= LogLevel.Warning and not LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                var time = journal.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                journal.Write($"{time} {logLevel} {category}: {formatter(state, exception)}{(exception is null ? string.Empty : Environment.NewLine + exception)}{Environment.NewLine}");
            }
        }
    }

    private DateTimeOffset Now => clock.GetLocalNow();
}
