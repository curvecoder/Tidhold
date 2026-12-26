namespace Tidhold.Sync.Profiles;

/// <summary>
/// The files of the state of a link. The user may have put others beside them, or have chosen a folder that already held
/// some: only these are ever copied or deleted.
/// </summary>
internal static class StateFiles
{
    public const string Database = "sync.db";

    public const string Password = "password.dat";

    /// <summary>File held open while a program has the state.</summary>
    public const string Reservation = "in-use";

    // SQLite keeps two more files beside its database while it is open, and after a cut.
    private static readonly string[] Content = [Database, Database + "-wal", Database + "-shm", Password];

    /// <summary>Whether a folder holds the state of a link.</summary>
    public static bool IsState(string folder) => File.Exists(Path.Combine(folder, Database));

    /// <summary>The files to take along when the state moves.</summary>
    public static IEnumerable<string> Of(string folder) => Content.Select(name => Path.Combine(folder, name)).Where(File.Exists);

    /// <summary>Deletes the state. Whoever calls it has the reservation, which <see cref="Release"/> deletes last.</summary>
    public static void Delete(string folder)
    {
        foreach (var file in Of(folder).ToList())
        {
            File.Delete(file);
        }
    }

    /// <summary>Deletes the reservation once it is closed, and the folder if nothing else is in it.</summary>
    public static void Release(string folder)
    {
        File.Delete(Path.Combine(folder, Reservation));
        if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
        {
            Directory.Delete(folder);
        }
    }
}
