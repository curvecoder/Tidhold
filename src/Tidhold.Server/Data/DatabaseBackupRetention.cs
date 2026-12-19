using Microsoft.Extensions.Options;

namespace Tidhold.Server.Data;

/// <summary>Deletes the oldest backups beyond the number to keep.</summary>
internal sealed class DatabaseBackupRetention(DatabaseLocation location, IOptions<DatabaseOptions> options, ILogger<DatabaseBackupRetention> logger)
{
    public void Prune()
    {
        var backups = Directory.GetFiles(location.BackupDirectory, $"{DatabaseBackupWriter.FilePrefix}*{DatabaseBackupWriter.FileExtension}")
            .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
            .Skip(options.Value.BackupsToKeep);
        foreach (var backup in backups)
        {
            File.Delete(backup);
            logger.LogInformation("Deleted the database backup {Backup}, beyond the {Count} to keep", backup, options.Value.BackupsToKeep);
        }
    }
}
