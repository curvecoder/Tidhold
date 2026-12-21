using Microsoft.Extensions.Options;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Security;

/// <summary>Only writer of the security log file, so requests never wait for the disk or for each other.</summary>
internal sealed partial class SecurityLogWriter(
    SecurityLogQueue queue,
    IOptions<SecurityLogOptions> options,
    IOptions<StorageOptions> storage,
    ILogger<SecurityLogWriter> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var line in queue.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
            {
                await AppendAsync(line, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful stop: the lines still queued are written below, so an attack seen just before a restart still reaches fail2ban.
            while (queue.Reader.TryRead(out var line))
            {
                await AppendAsync(line, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private async Task AppendAsync(string line, CancellationToken cancellationToken)
    {
        var path = string.IsNullOrWhiteSpace(options.Value.LogFile)
            ? Path.Combine(storage.Value.DataDirectory, "logs", "security.log")
            : options.Value.LogFile;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            var dropped = queue.TakeDroppedCount();
            if (dropped > 0)
            {
                LogLinesDropped(logger, dropped);
            }

            // Opened for each line so that logrotate can move or truncate the file at any time.
            await File.AppendAllTextAsync(path, line + "\n", cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The line is already in the application log. The writer keeps going so the next lines still reach the file.
            LogSecurityLogNotWritable(logger, path, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} security log lines were dropped because the queue was full. Raise Tidhold:Security:QueueCapacity or check the disk")]
    private static partial void LogLinesDropped(ILogger logger, long count);

    [LoggerMessage(Level = LogLevel.Error, Message = "The security log {Path} is not writable, so fail2ban will not see this event")]
    private static partial void LogSecurityLogNotWritable(ILogger logger, string path, Exception exception);
}
