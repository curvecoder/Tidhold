using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl.Backups;

/// <summary>
/// Leaves <see cref="BackupStatus"/> beside the database, where the server reads it to show the last backup and to raise an
/// alert when it failed (ADR 0050). It runs as the service account, which owns that folder.
/// </summary>
internal sealed class BackupStatusRecorder(IOptions<ReleasesOptions> options, TextWriter output)
{
    private string? Folder => Path.GetDirectoryName(options.Value.DatabaseFile);

    /// <summary>When the last copy that passed its check was finished, read from the status left by the previous backup.</summary>
    public DateTimeOffset? LastSuccessAt()
    {
        if (Folder is not { } folder)
        {
            return null;
        }

        var file = new FileInfo(Path.Combine(folder, BackupStatus.FileName));
        if (!file.Exists || file.LinkTarget is not null || file.Length > BackupManifest.MaximumBytes)
        {
            return null;
        }

        try
        {
            using var stream = file.OpenRead();
            return JsonSerializer.Deserialize<BackupStatus>(stream, BackupManifest.Json)?.LastSuccessAt;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            // A damaged status only loses the date of the last success: the new status starts again from this backup.
            return null;
        }
    }

    public async Task RecordAsync(BackupStatus status, CancellationToken cancellationToken)
    {
        if (Folder is not { } folder || !Directory.Exists(folder))
        {
            await output.WriteLineAsync($"The server will not be told about this backup: the folder of {options.Value.DatabaseFile} does not exist.").ConfigureAwait(false);
            return;
        }

        // Written whole to a new file, then renamed over the old one, so that the server never reads half a status.
        var temporary = Path.Combine(folder, $".{BackupStatus.FileName}.{Guid.NewGuid():N}");
        try
        {
            var stream = OwnerOnlyFiles.CreateNew(temporary);
            await using (stream.ConfigureAwait(false))
            {
                await JsonSerializer.SerializeAsync(stream, status, BackupManifest.Json, cancellationToken).ConfigureAwait(false);
            }

            File.Move(temporary, Path.Combine(folder, BackupStatus.FileName), overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            File.Delete(temporary);
            // The backup itself is done or failed already. Only what the server shows is lost, so say it and go on.
            await output.WriteLineAsync($"The server will not be told about this backup: {exception.Message}").ConfigureAwait(false);
        }
    }
}
