using Microsoft.Extensions.Options;

namespace Tidhold.Server.Data;

/// <summary>Deletes the oldest backups beyond the number to keep.</summary>
internal sealed class DatabaseBackupRetention(DatabaseLocation location, IOptions<DatabaseOptions> options, ILogger<DatabaseBackupRetention> logger)
{
    /// <summary>
    /// Name of the file that names the copy made before an update of the database that has not succeeded yet. That copy is
    /// the one to return to, and a server that starts again every few seconds would soon replace it by later ones.
    /// </summary>
    private const string UnfinishedUpdateFile = "before-unfinished-update";

    private string UnfinishedUpdatePath => Path.Combine(location.BackupDirectory, UnfinishedUpdateFile);

    /// <summary>Keeps <paramref name="backup"/> until <see cref="EndUpdate"/>, unless an earlier attempt already named its own.</summary>
    public void BeginUpdate(string backup)
    {
        if (!File.Exists(UnfinishedUpdatePath))
        {
            File.WriteAllText(UnfinishedUpdatePath, Path.GetFileName(backup));
        }
    }

    /// <summary>The database is up to date: the next update names its own copy.</summary>
    public void EndUpdate()
    {
        if (Directory.Exists(location.BackupDirectory))
        {
            File.Delete(UnfinishedUpdatePath);
        }
    }

    public void Prune()
    {
        var unfinished = File.Exists(UnfinishedUpdatePath) ? File.ReadAllText(UnfinishedUpdatePath) : null;
        var backups = Directory.GetFiles(location.BackupDirectory, $"{DatabaseBackupWriter.FilePrefix}*{DatabaseBackupWriter.FileExtension}")
            .Where(backup => !string.Equals(Path.GetFileName(backup), unfinished, StringComparison.Ordinal))
            .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
            .Skip(options.Value.BackupsToKeep - (unfinished is null ? 0 : 1));
        foreach (var backup in backups)
        {
            File.Delete(backup);
            logger.LogInformation("Deleted the database backup {Backup}, beyond the {Count} to keep", backup, options.Value.BackupsToKeep);
        }
    }
}
