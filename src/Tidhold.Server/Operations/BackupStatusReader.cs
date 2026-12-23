using System.Text.Json;
using Microsoft.Extensions.Options;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Operations;

/// <summary>Reads the status <c>tidholdctl backup</c> leaves in the data folder (ADR 0050).</summary>
internal sealed partial class BackupStatusReader(IOptions<StorageOptions> storage, ILogger<BackupStatusReader> logger)
{
    public async Task<BackupStatusReading> ReadAsync(CancellationToken cancellationToken)
    {
        var file = new FileInfo(Path.Combine(storage.Value.DataDirectory, BackupStatusReport.FileName));
        if (!file.Exists)
        {
            return BackupStatusReading.NoBackup;
        }

        if (file.LinkTarget is not null || file.Length > BackupStatusReport.MaximumBytes)
        {
            LogUnreadableStatus(file.FullName, "it is a link or too large");
            return BackupStatusReading.Damaged;
        }

        try
        {
            var stream = file.OpenRead();
            await using (stream.ConfigureAwait(false))
            {
                var report = await JsonSerializer.DeserializeAsync<BackupStatusReport>(stream, JsonSerializerOptions.Web, cancellationToken).ConfigureAwait(false);
                if (report is null || !report.IsWellFormed())
                {
                    LogUnreadableStatus(file.FullName, "its content is not a backup status");
                    return BackupStatusReading.Damaged;
                }

                return new BackupStatusReading(report, Unreadable: false);
            }
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            LogUnreadableStatus(file.FullName, exception.Message);
            return BackupStatusReading.Damaged;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The backup status {Path} cannot be read: {Reason}.")]
    private partial void LogUnreadableStatus(string path, string reason);
}
