using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl.Backups;

/// <summary>
/// Puts a copy back with the server stopped: the database, the Data Protection keys and the files of every storage location
/// (ADR 0050). It runs as the service account, started by <see cref="RestoreCoordinator"/>, so it can write nowhere the server
/// could not. What it replaces goes to a <c>.tidhold-replaced-&lt;time&gt;</c> folder at the root of each place, so that the
/// restore itself can be undone. Settings are left alone: the copy holds them for a server set up again by hand.
/// </summary>
internal sealed class BackupRestorer(
    IOptions<BackupsOptions> backups,
    IOptions<ReleasesOptions> releases,
    BackupCatalog catalog,
    TextWriter output,
    TimeProvider clock)
{
    // System folders on Linux, as the server refuses them for a storage location: a copied database naming one is not restored.
    private static readonly string[] SystemFolders = ["/bin", "/boot", "/dev", "/etc", "/lib", "/lib64", "/proc", "/run", "/sbin", "/sys", "/usr"];

    // SQLite's write-ahead log and shared memory: left in place, SQLite would replay the newer log onto the restored file.
    private static readonly string[] Companions = ["-wal", "-shm"];

    /// <summary>True when a restore failed after it had begun to put the copy back.</summary>
    public bool StoppedHalfWay { get; private set; }

    public async Task<bool> RestoreAsync(string name, bool force, CancellationToken cancellationToken)
    {
        var destination = backups.Value.Destination;
        if (destination.Length == 0 || !Directory.Exists(destination))
        {
            return await FailAsync($"The destination {destination} cannot be reached. Is its disk mounted?").ConfigureAwait(false);
        }

        // A disk nothing can write to needs no lock: no backup can change its copies while they are read. A restore from a
        // disk mounted read-only, the safe way to bring one back after a loss, goes on.
        using var held = DestinationLock.Take(destination);
        if (held.Busy is { } busy)
        {
            return await FailAsync($"{busy} Nothing was changed.").ConfigureAwait(false);
        }

        if (catalog.Find(name) is not { } copy)
        {
            return await FailAsync($"There is no copy named {name} in {destination}. Run tidholdctl backup --list to see the copies.").ConfigureAwait(false);
        }

        if (!copy.Passed && !force)
        {
            return await FailAsync($"The copy {name} did not pass its check, or has no manifest. Nothing was changed. Run tidholdctl backup --list to see why, and give --force to restore it anyway.").ConfigureAwait(false);
        }

        var database = Path.Combine(copy.Path, BackupLayout.DatabaseFolder, Path.GetFileName(releases.Value.DatabaseFile));
        if (!File.Exists(database))
        {
            return await FailAsync($"The copy {name} holds no database. Nothing was changed.").ConfigureAwait(false);
        }

        var integrity = BackupDatabase.CheckIntegrity(database);
        if (!BackupDatabase.IsHealthy(integrity) && !force)
        {
            return await FailAsync($"The database of the copy {name} fails its integrity check: {integrity} Nothing was changed. Give --force to restore it anyway.").ConfigureAwait(false);
        }

        IReadOnlyList<BackupLocation> locations;
        try
        {
            locations = BackupDatabase.ReadLocations(database);
        }
        catch (SqliteException exception)
        {
            return await FailAsync($"The storage locations of the copy {name} cannot be read: {exception.Message} Nothing was changed.").ConfigureAwait(false);
        }

        if (FindUnusableLocation(locations, force) is { } unusable)
        {
            return await FailAsync(unusable + " Nothing was changed.").ConfigureAwait(false);
        }

        return await PutBackAsync(copy, database, locations, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> PutBackAsync(BackupCopy copy, string database, IReadOnlyList<BackupLocation> locations, CancellationToken cancellationToken)
    {
        var asideName = FreeAsideName([.. locations.Select(location => location.RootPath), backups.Value.KeysDirectory]);
        try
        {
            await RestoreDatabaseAsync(database, asideName, cancellationToken).ConfigureAwait(false);
            await output.WriteLineAsync($"Database restored from {copy.Name}.").ConfigureAwait(false);

            // From here on nothing stops it: the database would describe files that were not put back.
            var keys = backups.Value.KeysDirectory;
            var copiedKeys = Path.Combine(copy.Path, BackupLayout.KeysFolder);
            if (Directory.Exists(copiedKeys))
            {
                OwnerOnlyFiles.CreateDirectory(keys);
                await ReportAsync("Keys", await TreeRestorer.RestoreAsync(copiedKeys, keys, Path.Combine(keys, asideName), CancellationToken.None).ConfigureAwait(false)).ConfigureAwait(false);
            }

            foreach (var location in locations)
            {
                var copied = Path.Combine(copy.Path, BackupLayout.FilesFolder, location.Id);
                if (!Directory.Exists(copied))
                {
                    await output.WriteLineAsync($"The copy holds no files of {location.Name}, which could not be reached when it was made: its files in {location.RootPath} were left as they are.").ConfigureAwait(false);
                    continue;
                }

                var result = await TreeRestorer.RestoreAsync(copied, location.RootPath, Path.Combine(location.RootPath, asideName), CancellationToken.None).ConfigureAwait(false);
                await ReportAsync($"Files of {location.Name}", result).ConfigureAwait(false);
            }

            // A backup disk that went away in the middle looks like a copy without the folders that were left.
            if (!File.Exists(database))
            {
                throw new IOException($"The copy {copy.Name} can no longer be read.");
            }

            StoppedHalfWay = false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return await FailAsync(StoppedHalfWay
                ? $"The restore stopped half-way: {exception.Message} What was replaced so far is in the {asideName} folders."
                : $"The database could not be put back: {exception.Message} Nothing was changed.").ConfigureAwait(false);
        }

        await output.WriteLineAsync($"What the restore replaced is kept in the {asideName} folders of the data folder, the keys folder and each storage location. Remove them once the server works as expected.").ConfigureAwait(false);
        await output.WriteLineAsync($"Settings were left as they are. The copy holds them in {Path.Combine(copy.Path, BackupLayout.SettingsFolder)} if this server is set up again.").ConfigureAwait(false);
        return true;
    }

    // A second restore within the same second would find the files of the first one in its way.
    private string FreeAsideName(IReadOnlyList<string> folders)
    {
        var data = Path.GetDirectoryName(releases.Value.DatabaseFile) ?? releases.Value.DatabaseFile;
        var time = clock.GetUtcNow();
        while (folders.Append(data).Any(folder => Path.Exists(Path.Combine(folder, BackupLayout.AsideNameOf(time)))))
        {
            time = time.AddSeconds(1);
        }

        return BackupLayout.AsideNameOf(time);
    }

    private async Task RestoreDatabaseAsync(string copied, string asideName, CancellationToken cancellationToken)
    {
        var target = releases.Value.DatabaseFile;
        var aside = Path.Combine(Path.GetDirectoryName(target) ?? target, asideName);
        // Written whole beside the database first: a full disk or an interruption then leaves the previous one in its place.
        var restoring = $"{target}.{clock.GetUtcNow():yyyyMMdd-HHmmss}.restoring";
        RemoveUnfinished(target);
        try
        {
            await WriteCopyAsync(copied, restoring, cancellationToken).ConfigureAwait(false);
            OwnerOnlyFiles.CreateDirectory(aside);
            Exchange(target, restoring, aside);
        }
        finally
        {
            File.Delete(restoring);
        }
    }

    // A restore stopped by Ctrl+C is killed, and leaves the copy it was writing. Only one restore runs at a time.
    private static void RemoveUnfinished(string target)
    {
        foreach (var left in Directory.EnumerateFiles(Path.GetDirectoryName(target) ?? ".", Path.GetFileName(target) + ".*.restoring"))
        {
            File.Delete(left);
        }
    }

    private static async Task WriteCopyAsync(string copied, string to, CancellationToken cancellationToken)
    {
        var reader = new FileStream(copied, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using (reader.ConfigureAwait(false))
        {
            var writer = OwnerOnlyFiles.CreateNew(to);
            await using (writer.ConfigureAwait(false))
            {
                await reader.CopyToAsync(writer, cancellationToken).ConfigureAwait(false);
                writer.Flush(flushToDisk: true);
            }
        }
    }

    // The database stays in its place until the copy takes it, in one step: started without one after a power cut, the server
    // would make an empty one. Its log goes aside just before, and comes back when the copy cannot take the place.
    private void Exchange(string target, string restoring, string aside)
    {
        var moved = new List<string>();
        StoppedHalfWay = true;
        try
        {
            if (File.Exists(target))
            {
                File.Copy(target, Path.Combine(aside, Path.GetFileName(target)));
            }

            foreach (var file in Companions.Select(companion => target + companion).Where(File.Exists))
            {
                File.Move(file, Path.Combine(aside, Path.GetFileName(file)));
                moved.Add(file);
            }

            File.Move(restoring, target, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            foreach (var file in moved)
            {
                File.Move(Path.Combine(aside, Path.GetFileName(file)), file);
            }

            StoppedHalfWay = false;
            throw;
        }
    }

    private Task ReportAsync(string what, TreeRestoreResult result) =>
        output.WriteLineAsync(string.Create(
            CultureInfo.InvariantCulture,
            $"{what}: {result.Restored} files restored, {result.Unchanged} unchanged, {result.SetAside} entries set aside."));

    // The copied database names the folders the files go back to. Each must be a storage location the server could have
    // accepted, and must exist: a disk not mounted yet would otherwise receive the files in the folder that hides it.
    private string? FindUnusableLocation(IReadOnlyList<BackupLocation> locations, bool force)
    {
        foreach (var location in locations)
        {
            var root = location.RootPath;
            if (!Path.IsPathFullyQualified(root) || string.Equals(Path.GetPathRoot(root), root, StringComparison.Ordinal) || IsSystemFolder(root))
            {
                return $"The storage location {location.Name} of the copy names {root}, which cannot hold files.";
            }

            if (FindOverlappedPlace(root) is { } place)
            {
                return $"The storage location {location.Name} of the copy names {root}, which overlaps {place}. Restoring its files there would set aside what the restore just put back.";
            }

            if (!Directory.Exists(root))
            {
                return $"The folder {root} of the storage location {location.Name} does not exist. Mount its disk, or create the folder for the service account, then try again.";
            }

            if (location.LacksItsDisk() && !force)
            {
                return $"The disk of the storage location {location.Name} is not mounted in {root}: {location.MarkerPath} is missing. Mount it, then try again. If this is a new disk, give --force.";
            }

            if (new DirectoryInfo(root).LinkTarget is not null)
            {
                return $"The folder {root} of the storage location {location.Name} is a link. Replace it with the real folder, then try again.";
            }
        }

        return null;
    }

    // A location may sit inside the data folder, as the default one does, but must not hold it, nor overlap the keys or the
    // copies: the files missing from the copy are set aside, and the database, the keys or the copies would be among them.
    private string? FindOverlappedPlace(string root)
    {
        var settings = backups.Value;
        var data = Path.GetDirectoryName(Path.GetFullPath(releases.Value.DatabaseFile));
        if (data is not null && BackupLayout.Holds(root, data))
        {
            return $"the data folder {data}";
        }

        if (BackupLayout.Overlaps(root, settings.KeysDirectory))
        {
            return $"the keys folder {settings.KeysDirectory}";
        }

        return settings.Destination.Length > 0 && BackupLayout.Overlaps(root, settings.Destination) ? $"the backup destination {settings.Destination}" : null;
    }

    private static bool IsSystemFolder(string root) =>
        !OperatingSystem.IsWindows() && Array.Exists(SystemFolders, folder => BackupLayout.Overlaps(root, folder));

    private async Task<bool> FailAsync(string message)
    {
        await output.WriteLineAsync(message).ConfigureAwait(false);
        return false;
    }
}
