using Microsoft.Extensions.Options;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Security;

internal sealed partial class FileSecurityEventLog(
    IOptions<SecurityLogOptions> options,
    IOptions<StorageOptions> storage,
    TimeProvider timeProvider,
    ILogger<FileSecurityEventLog> logger) : ISecurityEventLog, IDisposable
{
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    public async ValueTask WriteAsync(SecurityEvent securityEvent, CancellationToken cancellationToken = default)
    {
        var line = SecurityEventFormatter.Format(securityEvent, timeProvider.GetUtcNow(), options.Value.MaximumPathLength);
        LogSecurityEvent(logger, line);

        var path = string.IsNullOrWhiteSpace(options.Value.LogFile)
            ? Path.Combine(storage.Value.DataDirectory, "logs", "security.log")
            : options.Value.LogFile;
        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            await File.AppendAllTextAsync(path, line + "\n", cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The request that raised the event is not failed for it: the line is already in the application log above.
            LogSecurityLogNotWritable(logger, path, exception);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public void Dispose() => _writeGate.Dispose();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Security event: {Line}")]
    private static partial void LogSecurityEvent(ILogger logger, string line);

    [LoggerMessage(Level = LogLevel.Error, Message = "The security log {Path} is not writable; fail2ban will not see this event")]
    private static partial void LogSecurityLogNotWritable(ILogger logger, string path, Exception exception);
}
