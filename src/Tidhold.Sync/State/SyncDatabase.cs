using System.Text.Json;
using Microsoft.Data.Sqlite;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.State;

/// <summary>
/// What the client remembers between two rounds: the identity of the folder, the last known state of the server with its
/// cursor, and what both sides agreed on. Losing it loses no file: the next round compares both sides again.
/// </summary>
internal sealed class SyncDatabase : IPendingUploads, IDisposable
{
    private const string IdentityKey = "folder-id";
    private const string CursorKey = "cursor";
    private const string ListedKey = "listed-at";

    private const string SpaceKey = "space";
    private const string ReadOnlyKey = "read-only";
    private const string RunningKey = "running";
    private const string MarkKey = "mark";
    private const string NextMarkKey = "next-mark";
    private const string FirstKey = "first";

    private readonly SqliteConnection _connection;

    public SyncDatabase(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)) ?? ".");
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        try
        {
            Prepare();
        }
        catch
        {
            // A damaged file must stay free to be deleted.
            _connection.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Whether the last program did not end by itself, as after a power cut. The disk may then have lost files this database
    /// remembers, or brought old versions back. It stays true until <see cref="KeepAgreedOnlyWhereHeld"/>, even over a
    /// clean stop.
    /// </summary>
    public bool WasCutShort { get; private set; }

    /// <summary>Notes that the disk of the folder went away during a round, which makes it as doubtful as a power cut.</summary>
    public void NoteCut() => WasCutShort = true;

    /// <summary>Which files of the server the state is about: the whole home, or the folder an app password is limited to.</summary>
    public string? Space => ReadFact(SpaceKey);

    /// <summary>Whether the files could only be received at the last round.</summary>
    public bool WasReadOnly => ReadFact(ReadOnlyKey) is not null;

    /// <summary>Notes whether the files can only be received.</summary>
    public void NoteReadOnly(bool isReadOnly)
    {
        if (isReadOnly != WasReadOnly)
        {
            WriteFact(ReadOnlyKey, isReadOnly ? "yes" : null);
        }
    }

    public string? FolderIdentity => ReadFact(IdentityKey);

    /// <summary>Who is right about the files that were there before the link. Forgotten with <see cref="StartOver"/>.</summary>
    public FirstComparison First
    {
        get => Enum.TryParse<FirstComparison>(ReadFact(FirstKey), out var first) ? first : FirstComparison.KeepsBoth;
        set => WriteFact(FirstKey, value == FirstComparison.KeepsBoth ? null : value.ToString());
    }

    /// <summary>
    /// Whether a mark read in the folder is the one it should have. The next one counts too: a full disk or a stop between
    /// the two writes is not a restored backup.
    /// </summary>
    public bool Knows(string? mark) =>
        string.Equals(mark, ReadFact(MarkKey), StringComparison.Ordinal) || (mark is not null && string.Equals(mark, ReadFact(NextMarkKey), StringComparison.Ordinal));

    public string? Cursor => ReadFact(CursorKey);

    /// <summary>When the last full listing was read.</summary>
    public DateTimeOffset ListedAt =>
        long.TryParse(ReadFact(ListedKey), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var ticks)
            ? new DateTimeOffset(ticks, TimeSpan.Zero)
            : DateTimeOffset.MinValue;

    public Dictionary<string, AgreedEntry> ReadAgreed() =>
        Read("SELECT Path, Kind, Stamp, Tag, Hash FROM Agreed", reader => new AgreedEntry((EntryKind)reader.GetInt32(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)));

    /// <summary>What was agreed on at a path and below it.</summary>
    public Dictionary<string, AgreedEntry> ReadAgreedAtOrBelow(string path)
    {
        var (first, end) = Below(path);
        return Read(
            "SELECT Path, Kind, Stamp, Tag, Hash FROM Agreed WHERE Path = $path UNION ALL SELECT Path, Kind, Stamp, Tag, Hash FROM Agreed WHERE Path > $first AND Path < $end",
            reader => new AgreedEntry((EntryKind)reader.GetInt32(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)),
            ("$path", path), ("$first", first), ("$end", end));
    }

    /// <summary>
    /// The same without the digests of the contents, which only a move needs. The texts already in memory are used again:
    /// most entries are the same on both sides, and there may be hundreds of thousands of them.
    /// </summary>
    /// <param name="local">What the computer holds.</param>
    /// <param name="paths">The paths in memory.</param>
    public Dictionary<string, AgreedEntry> ReadAgreedVersions(IReadOnlyDictionary<string, LocalEntry> local, HashSet<string> paths) =>
        Read(
            "SELECT Path, Kind, Stamp, Tag FROM Agreed",
            reader =>
            {
                var (stamp, held) = (reader.GetString(2), local.GetValueOrDefault(reader.GetString(0))?.Stamp);
                return new AgreedEntry((EntryKind)reader.GetInt32(1), Shared(stamp, held), reader.GetString(3));
            },
            paths);

    /// <summary>
    /// Every path known of the server or agreed on, one after the other in the order of the database: a folder comes before
    /// all it holds. Nothing else may use the database until the end.
    /// </summary>
    public IEnumerable<(string Path, AgreedEntry? Agreed, RemoteEntry? Remote)> ReadBoth()
    {
        // The same tag is not read twice: it is the same for most of them.
        using var command = Command(
            """
            SELECT A.Path, A.Kind, A.Stamp, A.Tag, R.Kind, CASE WHEN R.Tag <> A.Tag THEN R.Tag END FROM Agreed A LEFT JOIN Remote R ON R.Path = A.Path
            UNION ALL
            SELECT Path, NULL, NULL, NULL, Kind, Tag FROM Remote R WHERE NOT EXISTS (SELECT 1 FROM Agreed WHERE Path = R.Path)
            ORDER BY 1
            """);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var agreed = reader.IsDBNull(1) ? null : new AgreedEntry((EntryKind)reader.GetInt32(1), reader.GetString(2), reader.GetString(3));
            var tag = reader.IsDBNull(5) ? agreed?.Tag ?? string.Empty : reader.GetString(5);
            var remote = reader.IsDBNull(4) ? null : new RemoteEntry((EntryKind)reader.GetInt32(4), tag);
            yield return (reader.GetString(0), agreed, remote);
        }
    }

    /// <summary>The files both sides agreed on with one of these sizes and dates.</summary>
    public IReadOnlyList<string> FindAgreed(IReadOnlyCollection<string> stamps)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT Path FROM Agreed WHERE Kind = $kind AND Stamp IN (SELECT value FROM json_each($stamps))";
        command.Parameters.AddWithValue("$kind", (int)EntryKind.File);
        command.Parameters.AddWithValue("$stamps", JsonSerializer.Serialize(stamps));
        using var reader = command.ExecuteReader();
        var found = new List<string>();
        while (reader.Read())
        {
            found.Add(reader.GetString(0));
        }

        return found;
    }

    /// <summary>What the server holds, with the texts already in memory used again.</summary>
    /// <param name="agreed">What both sides agreed on.</param>
    /// <param name="paths">The paths in memory.</param>
    public Dictionary<string, RemoteEntry> ReadRemoteVersions(IReadOnlyDictionary<string, AgreedEntry> agreed, HashSet<string> paths) =>
        Read(
            "SELECT Path, Kind, Tag FROM Remote",
            reader =>
            {
                var (tag, known) = (reader.GetString(2), agreed.GetValueOrDefault(reader.GetString(0))?.Tag);
                return new RemoteEntry((EntryKind)reader.GetInt32(1), Shared(tag, known));
            },
            paths);

    // The text already in memory when it is the same.
    private static string Shared(string text, string? held) => held is not null && string.Equals(text, held, StringComparison.Ordinal) ? held : text;

    public Dictionary<string, RemoteEntry> ReadRemote() =>
        Read("SELECT Path, Kind, Tag FROM Remote", reader => new RemoteEntry((EntryKind)reader.GetInt32(1), reader.GetString(2)));

    /// <summary>The paths of the server for which something is true, without holding the others.</summary>
    public IReadOnlyList<string> FindRemote(Func<string, RemoteEntry, bool> isWanted)
    {
        using var command = Command("SELECT Path, Kind, Tag FROM Remote");
        using var reader = command.ExecuteReader();
        var found = new List<string>();
        while (reader.Read())
        {
            var path = reader.GetString(0);
            if (isWanted(path, new RemoteEntry((EntryKind)reader.GetInt32(1), reader.GetString(2))))
            {
                found.Add(path);
            }
        }

        return found;
    }

    /// <summary>
    /// Begins with a folder. Whatever was agreed on with another one is forgotten: every file of it would look deleted here.
    /// </summary>
    public void StartOver(string identity, string space, FirstComparison first = FirstComparison.KeepsBoth)
    {
        using var transaction = _connection.BeginTransaction();
        Execute("DELETE FROM Agreed");
        Execute("DELETE FROM Remote");
        Execute("DELETE FROM Written");
        Execute("DELETE FROM Uploads");
        Execute("DELETE FROM Changes");
        Execute("DELETE FROM Facts WHERE Name <> $running", ("$running", RunningKey));
        WriteFact(IdentityKey, identity);
        WriteFact(SpaceKey, space);
        First = first;
        transaction.Commit();
    }

    /// <summary>
    /// Forgets what was agreed on wherever the folder holds something else now. After a cut or a restored backup, such a
    /// difference is not the work of the user: both sides are compared again, and nothing is deleted or replaced for it.
    /// </summary>
    public void KeepAgreedOnlyWhereHeld(IReadOnlyDictionary<string, LocalEntry> local)
    {
        using var transaction = _connection.BeginTransaction();
        foreach (var (path, agreed) in ReadAgreed())
        {
            if (!local.TryGetValue(path, out var held) || held.Kind != agreed.Kind || !string.Equals(held.Stamp, agreed.Stamp, StringComparison.Ordinal))
            {
                Execute("DELETE FROM Agreed WHERE Path = $path", ("$path", path));
            }
        }

        transaction.Commit();
        WasCutShort = false;
    }

    /// <summary>Notes that what the accident made doubtful was forgotten.</summary>
    public void EndAccident() => WasCutShort = false;

    /// <summary>Notes the mark the folder has and the one it is about to receive, before it is written there.</summary>
    public void BeginMark(string? current, string next)
    {
        using var transaction = _connection.BeginTransaction();
        WriteFact(MarkKey, current);
        WriteFact(NextMarkKey, next);
        transaction.Commit();
    }

    /// <summary>Notes that the folder has received its new mark: the one before is that of a backup from now on.</summary>
    public void EndMark(string mark)
    {
        using var transaction = _connection.BeginTransaction();
        WriteFact(MarkKey, mark);
        WriteFact(NextMarkKey, value: null);
        transaction.Commit();
    }

    /// <summary>
    /// What this computer changed on the server since it last read the journal. The journal must tell of each: if not, the
    /// server went back to an older backup. Each path leaves with the page that tells of it, even if the next page fails.
    /// </summary>
    public IReadOnlyCollection<string> ReadWritten() => Read("SELECT Path FROM Written", _ => true).Keys;

    public void ForgetWritten() => Execute("DELETE FROM Written");

    /// <summary>Notes that both sides hold the same entry. The state of the server known here follows.</summary>
    /// <param name="path">Path of the entry.</param>
    /// <param name="entry">What both sides hold.</param>
    /// <param name="wroteRemote">Whether this computer just wrote it on the server.</param>
    public void Agree(string path, AgreedEntry entry, bool wroteRemote = false)
    {
        using var transaction = _connection.BeginTransaction();
        NoteWritten(path, wroteRemote);
        Execute(
            "INSERT OR REPLACE INTO Agreed VALUES ($path, $kind, $stamp, $tag, $hash)",
            ("$path", path), ("$kind", (int)entry.Kind), ("$stamp", entry.Stamp), ("$tag", entry.Tag), ("$hash", entry.Hash));
        Execute("INSERT OR REPLACE INTO Remote VALUES ($path, $kind, $tag)", ("$path", path), ("$kind", (int)entry.Kind), ("$tag", entry.Tag));
        transaction.Commit();
    }

    /// <summary>Forgets an entry both sides lost.</summary>
    public void Forget(string path, bool wroteRemote = false)
    {
        using var transaction = _connection.BeginTransaction();
        NoteWritten(path, wroteRemote);
        Execute("DELETE FROM Agreed WHERE Path = $path", ("$path", path));
        Execute("DELETE FROM Remote WHERE Path = $path", ("$path", path));
        transaction.Commit();
    }

    /// <summary>Gives an entry, with all it holds, the new path both sides have for it.</summary>
    public void Move(string from, string to)
    {
        using var transaction = _connection.BeginTransaction();
        NoteWritten(from, wroteRemote: true);
        NoteWritten(to, wroteRemote: true);

        // What it holds first: moved below itself, the entry would otherwise be taken for a part of it and moved twice.
        var (first, end) = Below(from);
        Execute("UPDATE OR REPLACE Agreed SET Path = $to || substr(Path, length($from) + 1) WHERE Path > $first AND Path < $end", ("$from", from), ("$to", to), ("$first", first), ("$end", end));
        Execute("UPDATE OR REPLACE Remote SET Path = $to || substr(Path, length($from) + 1) WHERE Path > $first AND Path < $end", ("$from", from), ("$to", to), ("$first", first), ("$end", end));
        Execute("UPDATE OR REPLACE Agreed SET Path = $to WHERE Path = $from", ("$from", from), ("$to", to));
        Execute("UPDATE OR REPLACE Remote SET Path = $to WHERE Path = $from", ("$from", from), ("$to", to));
        transaction.Commit();
    }

    /// <summary>Gives what was agreed on at and below a path its new one, after a move the server told of.</summary>
    public void MoveHere(string from, string to)
    {
        using var transaction = _connection.BeginTransaction();
        var (first, end) = Below(from);
        Execute("UPDATE OR REPLACE Agreed SET Path = $to || substr(Path, length($from) + 1) WHERE Path > $first AND Path < $end", ("$from", from), ("$to", to), ("$first", first), ("$end", end));
        Execute("UPDATE OR REPLACE Agreed SET Path = $to WHERE Path = $from", ("$from", from), ("$to", to));
        transaction.Commit();
    }

    /// <summary>Forgets what was agreed at and below a path, whose name is taken by something else now.</summary>
    public void ForgetAgreedBelow(string path)
    {
        var (first, end) = Below(path);
        Execute("DELETE FROM Agreed WHERE Path = $path", ("$path", path));
        Execute("DELETE FROM Agreed WHERE Path > $first AND Path < $end", ("$first", first), ("$end", end));
    }

    /// <summary>Forgets what was agreed at and below several paths, all or none.</summary>
    public void ForgetAgreedBelow(IReadOnlyCollection<string> paths)
    {
        using var transaction = _connection.BeginTransaction();
        foreach (var path in paths)
        {
            ForgetAgreedBelow(path);
        }

        transaction.Commit();
    }

    /// <summary>Forgets what was agreed on at some paths, all or none.</summary>
    public void ForgetAgreedAt(IReadOnlyCollection<string> paths)
    {
        if (paths.Count == 0)
        {
            return;
        }

        using var transaction = _connection.BeginTransaction();
        foreach (var path in paths)
        {
            Execute("DELETE FROM Agreed WHERE Path = $path", ("$path", path));
        }

        transaction.Commit();
    }

    /// <summary>Forgets what was agreed on for some paths: both sides are compared there as for a new folder.</summary>
    public void ForgetAgreed(Func<string, bool> isConcerned) => ForgetAgreed((path, _) => isConcerned(path));

    /// <summary>Forgets what was agreed on for some entries, told by their path and by what they are.</summary>
    public void ForgetAgreed(Func<string, AgreedEntry, bool> isConcerned)
    {
        using var transaction = _connection.BeginTransaction();
        foreach (var path in ReadAgreed().Where(entry => isConcerned(entry.Key, entry.Value)).Select(entry => entry.Key))
        {
            Execute("DELETE FROM Agreed WHERE Path = $path", ("$path", path));
        }

        transaction.Commit();
    }

    /// <summary>Replaces all that is known of the server by a full listing.</summary>
    /// <param name="entries">Everything the server holds.</param>
    /// <param name="cursor">Place in the journal the listing stands for.</param>
    /// <param name="listedAt">When it was read.</param>
    /// <param name="doubtful">
    /// Entries whose state on the server may be older than what was agreed on, as after a restored backup. The agreement is
    /// dropped, so that both versions are kept and nothing is deleted.
    /// </param>
    public void ReplaceRemote(IEnumerable<KeyValuePair<string, RemoteEntry>> entries, string cursor, DateTimeOffset listedAt, IEnumerable<string> doubtful)
    {
        using var transaction = _connection.BeginTransaction();
        Execute("DELETE FROM Remote");
        WriteRemote(entries);
        foreach (var path in doubtful)
        {
            Execute("DELETE FROM Agreed WHERE Path = $path", ("$path", path));
        }

        Execute("DELETE FROM Written");

        WriteFact(CursorKey, cursor);
        WriteFact(ListedKey, listedAt.UtcTicks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        transaction.Commit();
    }

    /// <summary>
    /// Applies changes told by the server, with the cursor they lead to. What was known below <paramref name="replaced"/>
    /// is dropped first. The paths told are no longer waited for.
    /// </summary>
    /// <returns>Where the server holds anything else than what was known, as it does not after a change made from here.</returns>
    public IReadOnlyCollection<string> ApplyRemote(IReadOnlyCollection<string> replaced, IReadOnlyCollection<KeyValuePair<string, RemoteEntry>> entries, string cursor)
    {
        using var transaction = _connection.BeginTransaction();
        var before = new Dictionary<string, RemoteEntry>(StringComparer.Ordinal);
        foreach (var path in replaced)
        {
            foreach (var (known, entry) in ReadRemoteBelow(path))
            {
                before[known] = entry;
            }

            ForgetRemoteBelow(path);
            Execute("DELETE FROM Written WHERE Path = $path", ("$path", path));
        }

        WriteRemote(entries);
        WriteFact(CursorKey, cursor);
        transaction.Commit();
        var held = entries.Where(entry => entry.Value.Kind != EntryKind.Missing).ToDictionary(StringComparer.Ordinal);
        return [.. before.Keys.Where(path => !held.ContainsKey(path)), .. held.Where(entry => entry.Value != before.GetValueOrDefault(entry.Key)).Select(entry => entry.Key)];
    }

    /// <summary>What the server holds at a path, and what both sides agreed on there, or null.</summary>
    public (RemoteEntry? Remote, AgreedEntry? Agreed) ReadEntry(string path)
    {
        var remote = Read("SELECT Path, Kind, Tag FROM Remote WHERE Path = $path", reader => new RemoteEntry((EntryKind)reader.GetInt32(1), reader.GetString(2)), ("$path", path));
        var agreed = Read(
            "SELECT Path, Kind, Stamp, Tag, Hash FROM Agreed WHERE Path = $path",
            reader => new AgreedEntry((EntryKind)reader.GetInt32(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)),
            ("$path", path));
        return (remote.GetValueOrDefault(path), agreed.GetValueOrDefault(path));
    }

    public (Guid Id, string Stamp)? Find(string path)
    {
        using var command = Command("SELECT Id, Stamp FROM Uploads WHERE Path = $path", ("$path", path));
        using var reader = command.ExecuteReader();
        return reader.Read() && Guid.TryParse(reader.GetString(0), out var id) ? (id, reader.GetString(1)) : null;
    }

    IReadOnlyCollection<string> IPendingUploads.ReadPaths() => Read("SELECT Path FROM Uploads", _ => true).Keys;

    public void Remember(string path, Guid id, string stamp) =>
        Execute("INSERT OR REPLACE INTO Uploads VALUES ($path, $id, $stamp)", ("$path", path), ("$id", id.ToString("D")), ("$stamp", stamp));

    void IPendingUploads.Forget(string path) => Execute("DELETE FROM Uploads WHERE Path = $path", ("$path", path));

    /// <summary>Keeps a change to show it, and forgets the oldest ones above <paramref name="kept"/>.</summary>
    public void NoteChange(SyncChange change, int kept)
    {
        Execute(
            "INSERT INTO Changes (Action, Path, FromPath, At) VALUES ($action, $path, $from, $at)",
            ("$action", (int)change.Action), ("$path", change.Path), ("$from", change.From), ("$at", change.At.UtcTicks));
        Execute("DELETE FROM Changes WHERE Id <= (SELECT MAX(Id) FROM Changes) - $kept", ("$kept", kept));
    }

    /// <summary>The last changes, the newest first.</summary>
    public IReadOnlyList<SyncChange> ReadChanges()
    {
        using var command = Command("SELECT Action, Path, FromPath, At FROM Changes ORDER BY Id DESC");
        using var reader = command.ExecuteReader();
        var changes = new List<SyncChange>();
        while (reader.Read())
        {
            changes.Add(new SyncChange((SyncAction)reader.GetInt32(0), reader.GetString(1), reader.GetString(2), new DateTimeOffset(reader.GetInt64(3), TimeSpan.Zero)));
        }

        return changes;
    }

    public void Dispose()
    {
        if (_connection.State != System.Data.ConnectionState.Open)
        {
            return;
        }

        try
        {
            if (!WasCutShort)
            {
                WriteFact(RunningKey, value: null);
            }
        }
        catch (SqliteException)
        {
            // A disk that is full or gone. The next start takes this stop for a power cut, and deletes nothing at its first
            // round. The file must be closed all the same, or the link would stay in use until the program ends.
        }
        finally
        {
            _connection.Dispose();
        }
    }

    // Between which paths everything below one sorts: "0" is the character after "/". Asked this way, the database goes
    // straight to them. Compared by their beginning, all the paths would be read for each file of a round.
    private static (string First, string End) Below(string path) => (path + "/", path + "0");

    private Dictionary<string, RemoteEntry> ReadRemoteBelow(string path)
    {
        if (path.Length == 0)
        {
            return ReadRemote();
        }

        var (first, end) = Below(path);
        return Read(
            "SELECT Path, Kind, Tag FROM Remote WHERE Path = $path UNION ALL SELECT Path, Kind, Tag FROM Remote WHERE Path > $first AND Path < $end",
            reader => new RemoteEntry((EntryKind)reader.GetInt32(1), reader.GetString(2)),
            ("$path", path), ("$first", first), ("$end", end));
    }

    private void ForgetRemoteBelow(string path)
    {
        if (path.Length == 0)
        {
            Execute("DELETE FROM Remote");
            return;
        }

        var (first, end) = Below(path);
        Execute("DELETE FROM Remote WHERE Path = $path", ("$path", path));
        Execute("DELETE FROM Remote WHERE Path > $first AND Path < $end", ("$first", first), ("$end", end));
    }

    private void NoteWritten(string path, bool wroteRemote)
    {
        if (wroteRemote)
        {
            Execute("INSERT OR IGNORE INTO Written VALUES ($path)", ("$path", path));
        }
    }

    private void WriteRemote(IEnumerable<KeyValuePair<string, RemoteEntry>> entries)
    {
        foreach (var (path, entry) in entries.Where(entry => entry.Value.Kind != EntryKind.Missing))
        {
            Execute("INSERT OR REPLACE INTO Remote VALUES ($path, $kind, $tag)", ("$path", path), ("$kind", (int)entry.Kind), ("$tag", entry.Tag));
        }
    }

    private void Prepare()
    {
        _connection.Open();
        Execute(
            """
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = FULL;
            CREATE TABLE IF NOT EXISTS Facts (Name TEXT NOT NULL PRIMARY KEY, Value TEXT NOT NULL) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS Agreed (Path TEXT NOT NULL PRIMARY KEY, Kind INTEGER NOT NULL, Stamp TEXT NOT NULL, Tag TEXT NOT NULL, Hash TEXT NOT NULL) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS Remote (Path TEXT NOT NULL PRIMARY KEY, Kind INTEGER NOT NULL, Tag TEXT NOT NULL) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS Written (Path TEXT NOT NULL PRIMARY KEY) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS Uploads (Path TEXT NOT NULL PRIMARY KEY, Id TEXT NOT NULL, Stamp TEXT NOT NULL) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS Changes (Id INTEGER PRIMARY KEY AUTOINCREMENT, Action INTEGER NOT NULL, Path TEXT NOT NULL, FromPath TEXT NOT NULL, At INTEGER NOT NULL);
            """);
        WasCutShort = ReadFact(RunningKey) is not null;
        WriteFact(RunningKey, "1");
    }

    private string? ReadFact(string name)
    {
        using var command = Command("SELECT Value FROM Facts WHERE Name = $name", ("$name", name));
        return command.ExecuteScalar() as string;
    }

    private void WriteFact(string name, string? value)
    {
        if (value is null)
        {
            Execute("DELETE FROM Facts WHERE Name = $name", ("$name", name));
            return;
        }

        Execute("INSERT OR REPLACE INTO Facts VALUES ($name, $value)", ("$name", name), ("$value", value));
    }

    private Dictionary<string, T> Read<T>(string query, Func<SqliteDataReader, T> describe, params (string Name, object Value)[] values) => Read(query, describe, paths: null, values);

    private Dictionary<string, T> Read<T>(string query, Func<SqliteDataReader, T> describe, HashSet<string>? paths, params (string Name, object Value)[] values)
    {
        using var command = Command(query, values);
        using var reader = command.ExecuteReader();
        var found = new Dictionary<string, T>(StringComparer.Ordinal);
        while (reader.Read())
        {
            var path = reader.GetString(0);
            found[paths?.TryGetValue(path, out var held) == true ? held : path] = describe(reader);
        }

        return found;
    }

    private void Execute(string statement, params (string Name, object Value)[] values)
    {
        using var command = Command(statement, values);
        command.ExecuteNonQuery();
    }

    private SqliteCommand Command(string statement, params (string Name, object Value)[] values)
    {
        var command = _connection.CreateCommand();
        command.CommandText = statement;
        foreach (var (name, value) in values)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return command;
    }
}
