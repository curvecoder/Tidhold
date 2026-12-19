using Microsoft.Data.Sqlite;

namespace Tidhold.Server.Data;

/// <summary>Copies the database with SQLite's online backup, which gives a consistent file even with the write-ahead log in use.</summary>
internal sealed class DatabaseBackupWriter(DatabaseLocation location, TimeProvider timeProvider)
{
    public const string FilePrefix = "tidhold-";
    public const string FileExtension = ".db";

    public string Write()
    {
        Directory.CreateDirectory(location.BackupDirectory);
        // The name sorts in time order, which is what the retention relies on.
        var name = $"{FilePrefix}{timeProvider.GetUtcNow():yyyyMMdd-HHmmss-fff}{FileExtension}";
        var target = Path.Combine(location.BackupDirectory, name);

        using var source = new SqliteConnection(Unpooled(location.DatabasePath, SqliteOpenMode.ReadOnly));
        using var destination = new SqliteConnection(Unpooled(target, SqliteOpenMode.ReadWriteCreate));
        source.Open();
        destination.Open();
        source.BackupDatabase(destination);

        return target;
    }

    // Unpooled so the backup file is closed as soon as the copy ends and can be moved or deleted by the administrator.
    private static string Unpooled(string path, SqliteOpenMode mode) =>
        new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString();
}
