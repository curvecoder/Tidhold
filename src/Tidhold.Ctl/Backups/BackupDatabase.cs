using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Tidhold.Ctl.Backups;

/// <summary>
/// The database part of a copy (ADR 0050): SQLite's online backup, which reads one consistent state of the database while
/// the server keeps writing through its write-ahead log. A plain file copy could mix pages of two states.
/// </summary>
internal static class BackupDatabase
{
    // Lines of integrity_check kept in the manifest. A damaged file can report thousands.
    private const int IntegrityLines = 10;

    private const string Healthy = "ok";

    /// <summary>Copies <paramref name="source"/> to <paramref name="target"/>, a new file only its owner can read.</summary>
    public static void Copy(string source, string target)
    {
        // Created first, empty, so that the mode is set before any page is written.
        using (OwnerOnlyFiles.CreateNew(target))
        {
            // Nothing to write: SQLite fills the file below.
        }

        using var from = Open(source, SqliteOpenMode.ReadOnly);
        using var to = Open(target, SqliteOpenMode.ReadWrite);
        from.Open();
        to.Open();
        from.BackupDatabase(to);

        // The copy keeps the journal mode of the source. In rollback mode it is one self-contained file, which can be
        // opened read-only from a disk the reader cannot write, and needs no -wal or -shm beside it.
        using var command = to.CreateCommand();
        command.CommandText = "PRAGMA journal_mode = DELETE";
        command.ExecuteNonQuery();
    }

    /// <summary>Runs <c>PRAGMA integrity_check</c> on a copied database opened read-only.</summary>
    /// <returns><c>ok</c>, or the problems SQLite found.</returns>
    public static string CheckIntegrity(string file)
    {
        try
        {
            using var connection = Open(file, SqliteOpenMode.ReadOnly);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = string.Create(CultureInfo.InvariantCulture, $"PRAGMA integrity_check({IntegrityLines})");
            using var reader = command.ExecuteReader();
            var lines = new List<string>();
            while (reader.Read())
            {
                lines.Add(reader.GetString(0));
            }

            return string.Join(" ", lines);
        }
        catch (SqliteException exception)
        {
            // A file that is not a database at all ends here: the check reports it as damaged.
            return exception.Message;
        }
    }

    public static bool IsHealthy(string integrity) => string.Equals(integrity, Healthy, StringComparison.Ordinal);

    /// <summary>The storage locations of a copied database, by name.</summary>
    public static IReadOnlyList<BackupLocation> ReadLocations(string file)
    {
        using var connection = Open(file, SqliteOpenMode.ReadOnly);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM StorageLocations ORDER BY Name";
        using var reader = command.ExecuteReader();

        // A copy made before the markers existed has no such column.
        var hasMarkers = Enumerable.Range(0, reader.FieldCount).Any(column => string.Equals(reader.GetName(column), "Marker", StringComparison.Ordinal));
        var locations = new List<BackupLocation>();
        while (reader.Read())
        {
            locations.Add(new BackupLocation(
                reader.GetGuid(reader.GetOrdinal("Id")).ToString("D"),
                reader.GetString(reader.GetOrdinal("Name")),
                reader.GetString(reader.GetOrdinal("RootPath")),
                hasMarkers && reader.GetInt64(reader.GetOrdinal("Marker")) != 0));
        }

        return locations;
    }

    // Unpooled, so that the file is closed when the connection is: the copy is renamed and may be removed right after.
    private static SqliteConnection Open(string file, SqliteOpenMode mode) =>
        new(new SqliteConnectionStringBuilder { DataSource = file, Mode = mode, Pooling = false }.ToString());
}
