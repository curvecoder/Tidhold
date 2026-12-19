using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Data;

/// <summary>Resolves the database file and backup folder from the data directory and the database settings.</summary>
internal sealed class DatabaseLocation(IOptions<StorageOptions> storage, IOptions<DatabaseOptions> database)
{
    public string DatabasePath => Path.Combine(storage.Value.DataDirectory, database.Value.FileName);

    public string BackupDirectory => string.IsNullOrWhiteSpace(database.Value.BackupDirectory)
        ? Path.Combine(storage.Value.DataDirectory, "backups")
        : database.Value.BackupDirectory;

    /// <summary>
    /// Connection used by the application. It never creates the file: if the database disappears, requests and the health
    /// check fail instead of silently starting over with an empty database. Only the start-up migration creates it.
    /// </summary>
    public string ConnectionString => new SqliteConnectionStringBuilder
    {
        DataSource = DatabasePath,
        Mode = SqliteOpenMode.ReadWrite,
    }.ToString();
}
