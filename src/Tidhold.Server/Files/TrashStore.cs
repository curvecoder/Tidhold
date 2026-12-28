using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>Why a trash entry could not be restored.</summary>
internal enum TrashRestoreFailure
{
    /// <summary>The disk that holds the trash entry cannot be reached.</summary>
    LocationUnavailable,

    /// <summary>The files of the entry are no longer on the disk. The entry was dropped.</summary>
    FilesGone,

    /// <summary>A file has the name of a folder of the path the entry goes back to.</summary>
    ParentIsAFile,

    /// <summary>No numbered name fits the rules of names and paths.</summary>
    NameUnavailable,
}

/// <summary>The path an entry was restored to, or why it was not.</summary>
internal sealed record TrashRestore(string? Path, TrashRestoreFailure? Failure);

/// <summary>
/// Keeps deleted entries in a <c>trash</c> folder of the storage location that held them, one folder per owner then one per
/// entry, out of reach of every file path (ADR 0019).
/// </summary>
internal sealed partial class TrashStore(
    TidholdDbContext database,
    TimeProvider clock,
    HomeMoveCopier copier,
    FileNameRules rules,
    StorageUsageCache usages,
    ILogger<TrashStore> logger)
{
    /// <summary>Folder of a location that holds the trash.</summary>
    public const string Folder = "trash";

    /// <summary>Folder of the trash where a restore to another location copies the entry before placing it.</summary>
    public const string RestoringFolder = ".restoring";

    /// <summary>Highest number tried after a name when the original name is taken.</summary>
    private const int MaximumNameNumber = 999;

    /// <summary>Folder of the trash of <paramref name="ownerId"/> in a location.</summary>
    public static string OwnerFolderOf(string locationRoot, Guid ownerId) => Path.Combine(locationRoot, Folder, ownerId.ToString("N"));

    /// <summary>Folder that holds the files of <paramref name="item"/>.</summary>
    public static string ItemFolderOf(string locationRoot, TrashItem item) => Path.Combine(OwnerFolderOf(locationRoot, item.OwnerId), item.Id.ToString("N"));

    /// <summary>Moves the entry the grant points at to its owner's trash and records it.</summary>
    /// <exception cref="IOException">
    /// The file system refused the move, or a link is on the way to the trash. Nothing was moved and no entry is recorded.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">The server lacks a permission. Nothing was moved.</exception>
    public async Task MoveToTrashAsync(FileAccessGrant grant, string homePath, string deletedBy, CancellationToken cancellationToken)
    {
        var isFolder = Directory.Exists(grant.FullPath);
        var item = new TrashItem
        {
            Id = Guid.CreateVersion7(),
            OwnerId = grant.OwnerId,
            LocationId = grant.LocationId,
            Path = homePath,
            Name = homePath[(homePath.LastIndexOf('/') + 1)..],
            IsFolder = isFolder,
            Size = isFolder ? 0 : new FileInfo(grant.FullPath).Length,
            DeletedBy = deletedBy,
            DeletedAt = clock.GetUtcNow(),
        };

        // The folder exists before the row, so that a pass of the purge never finds a row without its folder while it is moved.
        var folder = ItemFolderOf(grant.LocationRootPath, item);
        RefuseLinks(grant.LocationRootPath, folder);
        Directory.CreateDirectory(folder);
        database.TrashItems.Add(item);
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var target = Path.Combine(folder, item.Name);
        try
        {
            MoveEntry(grant.FullPath, target, isFolder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The entry is still in the home: the row and its empty folder would show a deletion that did not happen.
            await DropAsync(item.Id, CancellationToken.None).ConfigureAwait(false);
            FolderTreeRemover.Delete(folder);
            throw;
        }

        // Measured once in the trash, so that the delete itself is a single rename, however large the folder.
        if (isFolder)
        {
            // The entry is already in the trash: its size is recorded even when the client left meanwhile.
            var size = FolderSize.Measure(target, CancellationToken.None);
            await database.TrashItems.Where(entry => entry.Id == item.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.Size, size), CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>The entries of the owner's trash, newest first, all of them or those a search finds.</summary>
    public async Task<List<TrashItem>> ListAsync(Guid ownerId, NameSearch? search, int limit, CancellationToken cancellationToken)
    {
        var items = database.TrashItems.AsNoTracking().Where(item => item.OwnerId == ownerId).OrderByDescending(item => item.DeletedAt);
        if (search is null)
        {
            return await items.Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
        }

        // SQLite does not leave accents aside, and never waits for the disk: a large trash is read on a thread of its own, name
        // by name, or the few threads of a small server would be kept busy.
        var names = items.Select(item => new { item.Id, item.Name, item.Path }).AsEnumerable();
        var found = await Task.Factory.StartNew(
            () => names
                .TakeWhile(_ => !cancellationToken.IsCancellationRequested)
                .Where(item => search.Matches(search.IsAboutPaths ? $"/{item.Path}" : item.Name))
                .Select(item => item.Id)
                .Take(limit)
                .ToList(),
            cancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return await items.Where(item => found.Contains(item.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The entry <paramref name="id"/> when it belongs to <paramref name="ownerId"/>.</summary>
    public Task<TrashItem?> FindAsync(Guid ownerId, Guid id, CancellationToken cancellationToken) =>
        database.TrashItems.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id && item.OwnerId == ownerId, cancellationToken);

    /// <summary>
    /// Puts the entry back below <paramref name="parent"/>, the folder it was deleted from, creating it when it is gone and
    /// numbering the name when it is taken. An entry kept in another location than the home is copied and checked.
    /// </summary>
    /// <exception cref="IOException">The file system refused the restore. The entry stays in the trash.</exception>
    /// <exception cref="HomeMoveException">The copy to the home's location failed its check. The entry stays in the trash.</exception>
    public async Task<TrashRestore> RestoreAsync(TrashItem item, FileAccessGrant parent, HomePathFollower follower, CancellationToken cancellationToken)
    {
        var location = await LocationOfAsync(item, cancellationToken).ConfigureAwait(false);
        if (location is null)
        {
            return new TrashRestore(null, TrashRestoreFailure.LocationUnavailable);
        }

        var folder = ItemFolderOf(location.RootPath, item);
        RefuseLinks(location.RootPath, folder);
        if (NameOnDisk(folder, item) is not { } name)
        {
            await DropAsync(item.Id, cancellationToken).ConfigureAwait(false);
            return new TrashRestore(null, TrashRestoreFailure.FilesGone);
        }

        // Another disk: copied before the home is held, since a large entry takes minutes and the account's other changes wait.
        var staging = item.LocationId == parent.LocationId ? null : Path.Combine(parent.LocationRootPath, Folder, RestoringFolder, Guid.NewGuid().ToString("N"));
        TrashRestore restored;
        try
        {
            if (staging is not null)
            {
                RefuseLinks(parent.LocationRootPath, staging);
                await copier.CopyAsync(folder, staging, _ => { }, cancellationToken).ConfigureAwait(false);
            }

            restored = await PlaceAsync(item, Path.Combine(staging ?? folder, name), parent, follower, cancellationToken).ConfigureAwait(false);
            if (restored.Path is null)
            {
                return restored;
            }
        }
        finally
        {
            RemoveStaging(staging);
        }

        RemoveItemFolder(folder);
        return restored;
    }

    // Each entry has its own folder, which holds nothing else. An entry deleted under a version before 0.11 may still have there
    // the decomposed name a Mac sent, while its row was composed since. It must not be taken for gone, and its row dropped.
    private static string? NameOnDisk(string folder, TrashItem item)
    {
        if (Exists(Path.Combine(folder, item.Name)))
        {
            return item.Name;
        }

        return Directory.Exists(folder) && Directory.GetFileSystemEntries(folder) is [var only] ? Path.GetFileName(only) : null;
    }

    // Copied next to the target with a read-back check or already on its disk, the entry goes into place by one rename: the
    // home never shows a partial entry.
    private async Task<TrashRestore> PlaceAsync(TrashItem item, string source, FileAccessGrant parent, HomePathFollower follower, CancellationToken cancellationToken)
    {
        using var held = await follower.HoldAsync(parent.OwnerId, cancellationToken).ConfigureAwait(false);
        if (!await database.TrashItems.AnyAsync(entry => entry.Id == item.Id, cancellationToken).ConfigureAwait(false))
        {
            // Another request restored it while this one copied it from its disk: a second copy would be outside the quota.
            return new TrashRestore(null, TrashRestoreFailure.FilesGone);
        }

        if (!CreateParent(parent.FullPath))
        {
            return new TrashRestore(null, TrashRestoreFailure.ParentIsAFile);
        }

        if (FreeName(item, parent.FullPath) is not var (path, target))
        {
            return new TrashRestore(null, TrashRestoreFailure.NameUnavailable);
        }

        MoveEntry(source, target, item.IsFolder);

        // A share or link still naming the free path belongs to an entry that left without being forgotten. The restored entry
        // must not inherit it, and the disk has changed already, so this runs even when the client has left.
        await follower.ForgetAsync(parent.OwnerId, path, CancellationToken.None).ConfigureAwait(false);

        // The entry is back: its row goes while the home is held, so that it cannot be restored a second time.
        await DropAsync(item.Id, CancellationToken.None).ConfigureAwait(false);
        return new TrashRestore(path, null);
    }

    /// <summary>Deletes the files of the entry, then its row, and false when its disk cannot be reached.</summary>
    /// <exception cref="IOException">A file could not be deleted. The entry stays in the trash.</exception>
    public async Task<bool> DeleteForeverAsync(TrashItem item, CancellationToken cancellationToken)
    {
        var location = await LocationOfAsync(item, cancellationToken).ConfigureAwait(false);
        if (location is null)
        {
            return false;
        }

        var folder = ItemFolderOf(location.RootPath, item);
        RefuseLinks(location.RootPath, folder);
        if (Directory.Exists(folder))
        {
            FolderTreeRemover.Delete(folder);
        }

        await DropAsync(item.Id, CancellationToken.None).ConfigureAwait(false);

        // The only way bytes leave an account: its cached usage would otherwise refuse uploads until it expires.
        usages.Forget(item.OwnerId);
        return true;
    }

    /// <summary>Removes the row of an entry whose files are gone or were handled.</summary>
    public Task DropAsync(Guid id, CancellationToken cancellationToken) =>
        database.TrashItems.Where(entry => entry.Id == id).ExecuteDeleteAsync(cancellationToken);

    private async Task<StorageLocation?> LocationOfAsync(TrashItem item, CancellationToken cancellationToken)
    {
        var location = await database.StorageLocations.AsNoTracking().FirstAsync(entry => entry.Id == item.LocationId, cancellationToken).ConfigureAwait(false);
        return StorageLocationCatalog.IsAvailable(location) ? location : null;
    }

    private void RemoveStaging(string? staging)
    {
        try
        {
            if (staging is not null && Directory.Exists(staging))
            {
                FolderTreeRemover.Delete(staging);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The entry is back in the home, or the copy failed and says so itself. The next start removes what is left here.
            LogStagingKept(exception, staging ?? string.Empty);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove {Path}, used to restore an entry of the trash. The next start tries again.")]
    private partial void LogStagingKept(Exception exception, string path);

    private (string Path, string Target)? FreeName(TrashItem item, string parentFullPath)
    {
        var parentPath = item.Path.Contains('/', StringComparison.Ordinal) ? item.Path[..item.Path.LastIndexOf('/')] : string.Empty;
        for (var number = 1; number <= MaximumNameNumber; number++)
        {
            var name = number == 1 ? item.Name : NumberedName.Of(item.Name, number, item.IsFolder);
            var path = parentPath.Length == 0 ? name : $"{parentPath}/{name}";
            if (RelativePath.Parse(path, rules).Path is null)
            {
                return null;
            }

            var target = Path.Combine(parentFullPath, name);
            if (!Exists(target))
            {
                return (path, target);
            }
        }

        return null;
    }

    private static bool CreateParent(string parentFullPath)
    {
        try
        {
            Directory.CreateDirectory(parentFullPath);
            return true;
        }
        catch (IOException) when (HasFileOnTheWay(parentFullPath))
        {
            // A file now has the name of a folder of the path. The user renames it and restores again.
            return false;
        }
    }

    private static bool HasFileOnTheWay(string fullPath)
    {
        for (var current = fullPath; current is not null; current = Path.GetDirectoryName(current))
        {
            if (File.Exists(current))
            {
                return true;
            }
        }

        return false;
    }

    private static void MoveEntry(string source, string target, bool isFolder)
    {
        if (isFolder)
        {
            Directory.Move(source, target);
            return;
        }

        File.Move(source, target, overwrite: false);
    }

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    // A link planted at trash/ or trash/<owner> would send deleted files, and later a delete for good, to another place of the disk.
    internal static void RefuseLinks(string locationRoot, string folder)
    {
        if (FileAccessPolicy.HasLinkBelow(locationRoot, folder))
        {
            throw new IOException($"A link is on the way to the trash folder {folder}. The trash is not used through it.");
        }
    }

    // Links inside the entry are not followed: their targets are not part of what was deleted.
    private void RemoveItemFolder(string folder)
    {
        try
        {
            FolderTreeRemover.Delete(folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The entry is restored and its row is gone: the folder only takes disk space until the next start removes it.
            LogItemFolderKept(exception, folder);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The restored entry left {Folder} in the trash. The next start removes it.")]
    private partial void LogItemFolderKept(Exception exception, string folder);
}
