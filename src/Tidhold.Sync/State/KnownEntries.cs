using Microsoft.Data.Sqlite;
using Tidhold.Sync.Planning;

namespace Tidhold.Sync.State;

/// <summary>A file or a folder of the server, as the last round saw it.</summary>
/// <param name="Path">Its path.</param>
/// <param name="IsFolder">Whether it is a folder.</param>
internal sealed record KnownEntry(string Path, bool IsFolder)
{
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];
}

/// <summary>Reads what a link knows of the server, beside the rounds that go on.</summary>
internal static class KnownEntries
{
    /// <summary>All that the server holds, or nothing when no round has run yet.</summary>
    /// <param name="file">Database of the link.</param>
    public static IReadOnlyDictionary<string, RemoteEntry> ReadAll(string file)
    {
        var entries = new Dictionary<string, RemoteEntry>(StringComparer.Ordinal);
        if (!File.Exists(file))
        {
            return entries;
        }

        using var connection = Open(file);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Path, Kind, Tag FROM Remote";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            entries[reader.GetString(0)] = new RemoteEntry((EntryKind)reader.GetInt32(1), reader.GetString(2));
        }

        return entries;
    }

    private static SqliteConnection Open(string file)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false, Mode = SqliteOpenMode.ReadWrite }.ToString());
        connection.Open();
        return connection;
    }

    /// <summary>What a folder of the server holds, folders first, or nothing when no round has run yet.</summary>
    /// <param name="file">Database of the link.</param>
    /// <param name="folder">Path of the folder, or empty for the top.</param>
    public static IReadOnlyList<KnownEntry> Read(string file, string folder)
    {
        if (!File.Exists(file))
        {
            return [];
        }

        using var connection = Open(file);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Path, Kind FROM Remote WHERE substr(Path, 1, length($prefix)) = $prefix AND length(Path) > length($prefix) AND instr(substr(Path, length($prefix) + 1), '/') = 0";
        command.Parameters.AddWithValue("$prefix", folder.Length > 0 ? folder + "/" : string.Empty);
        using var reader = command.ExecuteReader();
        var entries = new List<KnownEntry>();
        while (reader.Read())
        {
            entries.Add(new KnownEntry(reader.GetString(0), reader.GetInt32(1) == (int)EntryKind.Folder));
        }

        return [.. entries.OrderBy(entry => !entry.IsFolder).ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}
