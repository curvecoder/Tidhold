using Microsoft.Data.Sqlite;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;

namespace Tidhold.Sync.State;

/// <summary>An entry known of the server, and what a full listing says of it now, or null when it is gone.</summary>
internal sealed record ListedChange(string Path, RemoteEntry Known, RemoteEntry? Listed);

/// <summary>
/// A full listing of the server while it is read (ADR 0081). It is kept in a temporary table of the database, so that
/// nothing of it stays in memory, and compared there with what is known. It goes away with the connection.
/// </summary>
internal sealed class RemoteListing : IDisposable
{
    // Written together: a transaction for each entry would take minutes.
    private const int Batch = 500;

    private readonly SqliteConnection _connection;
    private readonly List<ServerEntry> _waiting = new(Batch);

    public RemoteListing(SqliteConnection connection)
    {
        _connection = connection;
        Execute("DROP TABLE IF EXISTS temp.Listed");
        Execute("CREATE TEMP TABLE Listed (Path TEXT NOT NULL PRIMARY KEY, Kind INTEGER NOT NULL, Tag TEXT NOT NULL) WITHOUT ROWID");
    }

    /// <summary>Notes an entry of the server.</summary>
    public void Add(ServerEntry entry)
    {
        if (entry.Kind == EntryKind.Missing)
        {
            return;
        }

        _waiting.Add(entry);
        if (_waiting.Count == Batch)
        {
            Write();
        }
    }

    /// <summary>What the server holds at a path, or null.</summary>
    public RemoteEntry? Find(string path)
    {
        Write();
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT Kind, Tag FROM temp.Listed WHERE Path = $path";
        command.Parameters.AddWithValue("$path", path);
        using var reader = command.ExecuteReader();
        return reader.Read() ? new RemoteEntry((EntryKind)reader.GetInt32(0), reader.GetString(1)) : null;
    }

    /// <summary>What is known of the server and is not as listed. Nothing else may use the database until the end.</summary>
    public IEnumerable<ListedChange> ReadChanges()
    {
        Write();
        using var command = _connection.CreateCommand();
        command.CommandText =
            """
            SELECT R.Path, R.Kind, R.Tag, L.Kind, L.Tag FROM main.Remote R LEFT JOIN temp.Listed L ON L.Path = R.Path
            WHERE L.Path IS NULL OR L.Kind <> R.Kind OR L.Tag <> R.Tag
            """;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            yield return new ListedChange(
                reader.GetString(0),
                new RemoteEntry((EntryKind)reader.GetInt32(1), reader.GetString(2)),
                reader.IsDBNull(3) ? null : new RemoteEntry((EntryKind)reader.GetInt32(3), reader.GetString(4)));
        }
    }

    /// <summary>The paths whose agreed version is not the one listed.</summary>
    public IReadOnlyList<string> FindNotAsAgreed()
    {
        Write();
        using var command = _connection.CreateCommand();
        command.CommandText =
            """
            SELECT A.Path FROM main.Agreed A LEFT JOIN temp.Listed L ON L.Path = A.Path
            WHERE L.Path IS NULL OR L.Kind <> A.Kind OR L.Tag <> A.Tag
            """;
        using var reader = command.ExecuteReader();
        var found = new List<string>();
        while (reader.Read())
        {
            found.Add(reader.GetString(0));
        }

        return found;
    }

    /// <summary>Writes the last entries. To be called before the transaction in which the listing is applied.</summary>
    public void Complete() => Write();

    /// <summary>Makes what is known of the server the same as the listing. Only what differs is written.</summary>
    public void Apply()
    {
        Execute("DELETE FROM main.Remote WHERE NOT EXISTS (SELECT 1 FROM temp.Listed L WHERE L.Path = Remote.Path)");
        Execute(
            """
            INSERT OR REPLACE INTO main.Remote
            SELECT L.Path, L.Kind, L.Tag FROM temp.Listed L LEFT JOIN main.Remote R ON R.Path = L.Path
            WHERE R.Path IS NULL OR R.Kind <> L.Kind OR R.Tag <> L.Tag
            """);
    }

    public void Dispose() => Execute("DROP TABLE IF EXISTS temp.Listed");

    private void Write()
    {
        if (_waiting.Count == 0)
        {
            return;
        }

        // Deferred, it does not lock the database itself. Ended whatever happens: left open by a full disk, it would make all the
        // rounds that follow fail.
        using var transaction = _connection.BeginTransaction(deferred: true);
        using (var command = _connection.CreateCommand())
        {
            command.CommandText = "INSERT OR REPLACE INTO temp.Listed VALUES ($path, $kind, $tag)";
            var (path, kind, tag) = (command.Parameters.Add("$path", SqliteType.Text), command.Parameters.Add("$kind", SqliteType.Integer), command.Parameters.Add("$tag", SqliteType.Text));
            foreach (var entry in _waiting)
            {
                (path.Value, kind.Value, tag.Value) = (entry.Path, (int)entry.Kind, entry.Tag);
                command.ExecuteNonQuery();
            }
        }

        transaction.Commit();
        _waiting.Clear();
    }

    private void Execute(string statement)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = statement;
        command.ExecuteNonQuery();
    }
}
