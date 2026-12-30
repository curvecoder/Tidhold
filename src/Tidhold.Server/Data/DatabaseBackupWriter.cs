using Microsoft.Data.Sqlite;

namespace Tidhold.Server.Data;

/// <summary>Copies the database with SQLite's online backup, which gives a consistent file even with the write-ahead log in use.</summary>
internal sealed class DatabaseBackupWriter(DatabaseLocation location, TimeProvider timeProvider)
{
    public const string FilePrefix = "tidhold-";
    public const string FileExtension = ".db";
    private const string PartialExtension = ".partial";

    public string Write()
    {
        Directory.CreateDirectory(location.BackupDirectory);
        // The name sorts in time order, which is what the retention relies on.
        var name = $"{FilePrefix}{timeProvider.GetUtcNow():yyyyMMdd-HHmmss-fff}{FileExtension}";
        var target = Path.Combine(location.BackupDirectory, name);

        // It gets its name once whole: a rollback puts back the first backup of an update, even one a full disk cut short.
        var partial = target + PartialExtension;
        try
        {
            Copy(location.DatabasePath, partial);
            File.Move(partial, target);
        }
        finally
        {
            File.Delete(partial);
        }

        return target;
    }

    private static void Copy(string from, string to)
    {
        using var source = new SqliteConnection(Unpooled(from, SqliteOpenMode.ReadOnly));
        using var destination = new SqliteConnection(Unpooled(to, SqliteOpenMode.ReadWriteCreate));
        source.Open();
        destination.Open();
        source.BackupDatabase(destination);
    }

    // Unpooled so the backup file is closed as soon as the copy ends and can be moved or deleted by the administrator.
    private static string Unpooled(string path, SqliteOpenMode mode) =>
        new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString();
}
