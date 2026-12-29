using System.Text.Json;
using Microsoft.Data.Sqlite;
using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Tests;

/// <summary>Writes a whole state straight in the database, all at once: entry by entry, thousands of them would take minutes.</summary>
internal static class StateFiller
{
    public static void Fill(string database, IReadOnlyDictionary<string, AgreedEntry> agreed, IReadOnlyDictionary<string, RemoteEntry> remote)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            PRAGMA synchronous = OFF;
            BEGIN;
            DELETE FROM Agreed;
            DELETE FROM Remote;
            INSERT INTO Agreed SELECT value ->> 0, value ->> 1, value ->> 2, value ->> 3, '' FROM json_each($agreed);
            INSERT INTO Remote SELECT value ->> 0, value ->> 1, value ->> 2 FROM json_each($remote);
            COMMIT;
            """;
        command.Parameters.AddWithValue("$agreed", JsonSerializer.Serialize(agreed.Select(entry => new object[] { entry.Key, (int)entry.Value.Kind, entry.Value.Stamp, entry.Value.Tag })));
        command.Parameters.AddWithValue("$remote", JsonSerializer.Serialize(remote.Select(entry => new object[] { entry.Key, (int)entry.Value.Kind, entry.Value.Tag })));
        command.ExecuteNonQuery();
    }
}
