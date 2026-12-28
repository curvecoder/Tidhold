using Microsoft.Extensions.Options;

namespace Tidhold.Ctl;

/// <summary>
/// Puts back the database backup the server wrote before its last migration (ADR 0004, ADR 0012). The server must be
/// stopped: the replaced file and its SQLite log are set aside, never deleted.
/// </summary>
internal sealed class DatabaseRestorer(IOptions<ReleasesOptions> options, TimeProvider timeProvider)
{
    // The server names its backups tidhold-<UTC time>.db (DatabaseBackupWriter): a format, not a choice.
    private const string BackupPattern = "tidhold-*.db";

    // SQLite's write-ahead log and shared memory: left in place, SQLite would replay the newer log onto the restored file.
    private static readonly string[] Companions = ["-wal", "-shm"];

    /// <summary>
    /// The first backup written at or after <paramref name="sinceUtc"/>, or null. A release that failed to start and was
    /// started again wrote several, and only the first holds the database as the previous release left it.
    /// </summary>
    public string? FindBackupSince(DateTime sinceUtc)
    {
        var folder = options.Value.BackupDirectory;
        return Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, BackupPattern)
                .Select(file => (File: file, Written: File.GetLastWriteTimeUtc(file)))
                .Where(entry => entry.Written >= sinceUtc)
                .OrderBy(entry => entry.Written)
                .Select(entry => entry.File)
                .FirstOrDefault()
            : null;
    }

    /// <summary>
    /// Names the first path of the restore that is a link, or null. The data folder belongs to the server's account and
    /// tidholdctl runs as root: a link planted by a compromised server would let root write, or read, any file. It is
    /// asked before the server is stopped, so that a refusal leaves the server running, and again once it is stopped.
    /// </summary>
    public string? FindLinkProblem(string backup)
    {
        var database = options.Value.DatabaseFile;
        FileSystemInfo[] paths =
        [
            new DirectoryInfo(options.Value.BackupDirectory),
            new FileInfo(backup),
            new DirectoryInfo(Path.GetDirectoryName(database) ?? database),
            new FileInfo(database),
            .. Companions.Select(companion => new FileInfo(database + companion)),
        ];
        return paths.FirstOrDefault(path => path.LinkTarget is not null) is { } link
            ? $"{link.FullName} is a link. The restore was refused. Replace it with the real file or folder, then try again."
            : null;
    }

    /// <summary>
    /// Writes the backup beside the database, then puts it in its place in one step. The database in use is whole at every
    /// moment, so a machine that loses power meanwhile starts on the old one or on the restored one, never on half of each.
    /// After a crash of the server, its last changes may still be in the log, which is set aside an instant before: a power cut
    /// at that instant leaves the old database without them, and they are in the file whose name ends with the time.
    /// </summary>
    /// <returns>The name of the copy of the database that was replaced.</returns>
    public string Restore(string backup)
    {
        using var source = Backups.NoFollowFile.OpenRegular(backup, long.MaxValue)
            ?? throw new IOException($"{backup} is no longer a plain file.");
        return RestoreFrom(source);
    }

    /// <summary>What <see cref="Restore"/> does with the backup once it is open.</summary>
    internal string RestoreFrom(Stream source)
    {
        var database = options.Value.DatabaseFile;
        var suffix = $".replaced-{timeProvider.GetUtcNow():yyyyMMdd-HHmmss}";
        var incoming = $"{database}.restoring-{Guid.NewGuid():N}";
        var moved = new List<string>();
        try
        {
            WriteBeside(source, incoming, database);
            if (File.Exists(database))
            {
                File.Copy(database, database + suffix);
            }

            foreach (var companion in Companions.Where(companion => File.Exists(database + companion)))
            {
                File.Move(database + companion, database + companion + suffix);
                moved.Add(companion);
            }

            File.Move(incoming, database, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            File.Delete(incoming);
            PutBack(database, suffix, moved, exception);
            throw;
        }

        return Path.GetFileName(database + suffix);
    }

    // On the disk before it takes the place of the database, with the owner and mode the server's account needs.
    private static void WriteBeside(Stream source, string incoming, string database)
    {
        var existed = File.Exists(database);
        using var target = Backups.OwnerOnlyFiles.CreateNew(incoming);
        source.CopyTo(target);
        FileOwner.Copy(existed ? database : Path.GetDirectoryName(database) ?? database, target.SafeFileHandle);
        if (existed && !OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(target.SafeFileHandle, File.GetUnixFileMode(database));
        }

        target.Flush(flushToDisk: true);
    }

    // The log belongs to the database it was written for: without it, the last changes would be lost.
    private static void PutBack(string database, string suffix, List<string> moved, Exception cause)
    {
        try
        {
            foreach (var companion in moved)
            {
                File.Move(database + companion + suffix, database + companion);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new DatabaseNotPutBackException(
                $"{cause.Message} The log of the database could not be put back either: {exception.Message} It is in the files named {Path.GetFileName(database)}-*{suffix}. Rename them without this ending, then start the server.",
                exception);
        }
    }
}
