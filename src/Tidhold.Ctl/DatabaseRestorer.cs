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

    /// <summary>The newest backup written at or after <paramref name="sinceUtc"/>, or null.</summary>
    public string? FindBackupSince(DateTime sinceUtc)
    {
        var folder = options.Value.BackupDirectory;
        return Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, BackupPattern)
                .Select(file => (File: file, Written: File.GetLastWriteTimeUtc(file)))
                .Where(entry => entry.Written >= sinceUtc)
                .OrderByDescending(entry => entry.Written)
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

    /// <summary>Sets the database and its log aside, then writes the backup into the database file.</summary>
    /// <returns>The name of the database file that was set aside.</returns>
    public string Restore(string backup)
    {
        var database = options.Value.DatabaseFile;
        var suffix = $".replaced-{timeProvider.GetUtcNow():yyyyMMdd-HHmmss}";
        foreach (var companion in Companions.Where(companion => File.Exists(database + companion)))
        {
            File.Move(database + companion, database + companion + suffix);
        }

        var aside = database + suffix;
        if (File.Exists(database))
        {
            File.Copy(database, aside);
        }

        // Written into the existing file rather than replacing it, so that its owner and mode, those of the server's
        // account, stay as they are. FindLinkProblem has checked that it is not a link.
        using var source = Backups.NoFollowFile.OpenRegular(backup, long.MaxValue)
            ?? throw new IOException($"{backup} is no longer a plain file.");
        using var target = new FileStream(database, FileMode.Create, FileAccess.Write, FileShare.None);
        source.CopyTo(target);
        return Path.GetFileName(aside);
    }
}
