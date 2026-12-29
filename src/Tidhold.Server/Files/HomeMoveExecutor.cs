using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Files;

/// <summary>
/// Runs one move of a home (ADR 0013): copy to a staging folder of the target, switch the home to it, set the old folder
/// aside. State changes are conditional updates, so a cancel that wins the race is never overwritten.
/// </summary>
internal sealed partial class HomeMoveExecutor(
    TidholdDbContext database,
    HomeMoveCopier copier,
    IFreeSpaceReader freeSpace,
    HomeMoveQueue queue,
    HomeWriteLeases leases,
    IOptions<HomeMovesOptions> options,
    IOptions<StorageOptions> storage,
    TimeProvider timeProvider,
    ILogger<HomeMoveExecutor> logger)
{
    /// <summary>Folder of the target location where a home is copied before the switch.</summary>
    public const string StagingFolder = ".moves";

    /// <summary>Folder of the source location where the old home is kept until an administrator removes it.</summary>
    public const string SetAsideFolder = ".moved";

    private const long BytesPerMegabyte = 1024L * 1024;

    public Task<Guid?> FindNextAsync(CancellationToken cancellationToken) =>
        database.HomeMoves.AsNoTracking()
            .Where(move => move.State == HomeMoveState.Queued)
            .OrderBy(move => move.RequestedAt)
            .Select(move => (Guid?)move.Id)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Restarts the copies a stop cut short, and finishes the moves that had already switched.</summary>
    public async Task RecoverAsync(CancellationToken cancellationToken)
    {
        var interrupted = await database.HomeMoves.AsNoTracking()
            .Where(move => move.State == HomeMoveState.Copying || move.State == HomeMoveState.Switched)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        foreach (var move in interrupted)
        {
            var (source, target) = await LocationsOfAsync(move, cancellationToken).ConfigureAwait(false);
            if (move.State == HomeMoveState.Switched)
            {
                RemoveSwitchMark(StagingPathOf(move, target));
                await SetOldCopyAsideAsync(move, source, cancellationToken).ConfigureAwait(false);
                continue;
            }

            await RemoveUnrecordedSwitchAsync(move, target, cancellationToken).ConfigureAwait(false);
            DeleteStaging(StagingPathOf(move, target));
            await database.HomeMoves.Where(entry => entry.Id == move.Id && entry.State == HomeMoveState.Copying)
                .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.State, HomeMoveState.Queued).SetProperty(entry => entry.BytesCopied, 0), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    public async Task RunAsync(Guid moveId, CancellationToken stopping)
    {
        var started = await database.HomeMoves.Where(move => move.Id == moveId && move.State == HomeMoveState.Queued)
            .ExecuteUpdateAsync(setters => setters.SetProperty(move => move.State, HomeMoveState.Copying), stopping)
            .ConfigureAwait(false);
        if (started == 0)
        {
            return;
        }

        var move = await database.HomeMoves.AsNoTracking().FirstAsync(entry => entry.Id == moveId, stopping).ConfigureAwait(false);
        var (source, target) = await LocationsOfAsync(move, stopping).ConfigureAwait(false);
        var staging = StagingPathOf(move, target);
        using (var cancel = queue.Register(moveId, stopping))
        {
            try
            {
                await leases.BlockAsync(move.UserId, cancel.Token).ConfigureAwait(false);
                await CopyAsync(move, source, target, staging, cancel.Token).ConfigureAwait(false);
                if (!await SwitchAsync(move, target, staging).ConfigureAwait(false))
                {
                    DeleteStaging(staging);
                    return;
                }
            }
            catch (OperationCanceledException) when (!stopping.IsCancellationRequested)
            {
                // Cancelled by an administrator, whose request already saved the state. Only the partial copy is left to remove.
                DeleteStaging(staging);
                return;
            }
            catch (Exception exception) when (exception is HomeMoveException or IOException or UnauthorizedAccessException or DbException or DbUpdateException)
            {
                DeleteStaging(staging);
                await FailAsync(moveId, exception.Message, stopping).ConfigureAwait(false);
                return;
            }
            finally
            {
                leases.Unblock(move.UserId);
                queue.Unregister(moveId);
            }
        }

        await SetOldCopyAsideAsync(move, source, stopping).ConfigureAwait(false);
    }

    private static string HomePathOf(HomeMove move, StorageLocation source) => Path.Combine([source.RootPath, .. move.SourceFolder.Split('/')]);

    private static string FinalPathOf(HomeMove move, StorageLocation target) =>
        Path.Combine([target.RootPath, .. FileAccessPolicy.HomeFolderOf(move.UserId).Split('/')]);

    private static string StagingPathOf(HomeMove move, StorageLocation target) => Path.Combine(target.RootPath, StagingFolder, move.Id.ToString("N"));

    // Present from just before the copy takes its final place until the database knows it.
    private static string SwitchMarkOf(string staging) => staging + ".switching";

    // The folder of the mark is missing when the move left nothing in it, and its disk may be away: the mark only takes a name.
    private static void RemoveSwitchMark(string staging)
    {
        var mark = SwitchMarkOf(staging);
        if (File.Exists(mark))
        {
            File.Delete(mark);
        }
    }

    /// <summary>Folder where the old home of <paramref name="move"/> is kept.</summary>
    public static string SetAsidePathOf(Guid moveId, StorageLocation source) => Path.Combine(source.RootPath, SetAsideFolder, moveId.ToString("N"));

    private async Task<(StorageLocation Source, StorageLocation Target)> LocationsOfAsync(HomeMove move, CancellationToken cancellationToken)
    {
        var locations = await database.StorageLocations.AsNoTracking()
            .Where(location => location.Id == move.SourceLocationId || location.Id == move.TargetLocationId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return (locations.Single(location => location.Id == move.SourceLocationId), locations.Single(location => location.Id == move.TargetLocationId));
    }

    private async Task CopyAsync(HomeMove move, StorageLocation source, StorageLocation target, string staging, CancellationToken cancellationToken)
    {
        if (!StorageLocationCatalog.IsAvailable(source) || !StorageLocationCatalog.IsAvailable(target))
        {
            throw new HomeMoveException("The folder of the source or target location cannot be reached.");
        }

        var final = FinalPathOf(move, target);
        var home = HomePathOf(move, source);
        if (FileAccessPolicy.HasLinkBelow(source.RootPath, home) || FileAccessPolicy.HasLinkBelow(target.RootPath, final) || FileAccessPolicy.HasLinkBelow(target.RootPath, staging))
        {
            throw new HomeMoveException("A folder on the way to the home or to its new place is a link. Tidhold never creates one. Remove it on the server, then try again.");
        }

        // An empty folder is what a request that opened the home before an earlier move left behind: it holds nothing to lose.
        if (Directory.Exists(final) && !Directory.EnumerateFileSystemEntries(final).Any())
        {
            Directory.Delete(final);
        }

        if (Directory.Exists(final))
        {
            throw new HomeMoveException(
                $"The folder {Path.GetRelativePath(target.RootPath, final)} already exists in {target.Name}. Rename or remove it, then try again.");
        }

        Directory.CreateDirectory(home);
        var total = await HomeMoveCopier.MeasureAsync(home, cancellationToken).ConfigureAwait(false);
        var margin = storage.Value.MinimumFreeSpaceMegabytes * BytesPerMegabyte;
        if (freeSpace.GetAvailableBytes(target.RootPath) is { } available && available - margin < total)
        {
            throw new HomeMoveException(
                $"The target location has {available} bytes of free space. The home needs {total}, and {margin} must stay free: free some space, then try again.");
        }

        await database.HomeMoves.Where(entry => entry.Id == move.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.BytesTotal, total), cancellationToken)
            .ConfigureAwait(false);
        DeleteStaging(staging);
        var progress = new HomeMoveProgress();
        var timer = new PeriodicTimer(options.Value.ProgressSaveInterval, timeProvider);
        var saver = SaveProgressAsync(move.Id, progress, timer);
        try
        {
            await copier.CopyAsync(home, staging, progress.Add, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // Disposing the timer ends the saver's loop. The state saved next includes the final count.
            timer.Dispose();
            await saver.ConfigureAwait(false);
        }
    }

    // Each save is a single short update, not cancelled with the copy: the loop ends when the copy disposes the timer.
    private async Task SaveProgressAsync(Guid moveId, HomeMoveProgress progress, PeriodicTimer timer)
    {
        while (await timer.WaitForNextTickAsync(CancellationToken.None).ConfigureAwait(false))
        {
            var copied = progress.Bytes;
            try
            {
                await database.HomeMoves.Where(move => move.Id == moveId && move.State == HomeMoveState.Copying)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(move => move.BytesCopied, copied), CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (DbException exception)
            {
                // Progress is only shown to the administrator. A busy database must not stop the copy, the next tick saves it.
                LogProgressNotSaved(exception, moveId);
            }
        }
    }

    // Runs without the stop token: once the folder is renamed, the database must follow, or the home would point at the old
    // folder while its files sit in the target.
    private async Task<bool> SwitchAsync(HomeMove move, StorageLocation target, string staging)
    {
        var final = FinalPathOf(move, target);
        Directory.CreateDirectory(Path.GetDirectoryName(final) ?? target.RootPath);
        if (FileAccessPolicy.HasLinkBelow(target.RootPath, final))
        {
            throw new HomeMoveException("A folder on the way to the new place of the home became a link. Remove it on the server, then try again.");
        }

        var mark = SwitchMarkOf(staging);
        try
        {
            using (var written = new FileStream(mark, FileMode.Create, FileAccess.Write))
            {
                written.Flush(flushToDisk: true);
            }

            Directory.Move(staging, final);
            return await RecordSwitchAsync(move, target, staging, final).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is DbException or DbUpdateException)
        {
            // The home still points at the old folder, which is intact. The copy goes back to staging and is removed.
            Directory.Move(final, staging);
            throw new HomeMoveException($"The database could not record the new place of the home ({exception.Message}). Try again.", exception);
        }
        finally
        {
            File.Delete(mark);
        }
    }

    private async Task<bool> RecordSwitchAsync(HomeMove move, StorageLocation target, string staging, string final)
    {
        var transaction = await database.Database.BeginTransactionAsync(CancellationToken.None).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var switched = await database.HomeMoves.Where(entry => entry.Id == move.Id && entry.State == HomeMoveState.Copying)
                .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.State, HomeMoveState.Switched).SetProperty(entry => entry.BytesCopied, entry => entry.BytesTotal), CancellationToken.None)
                .ConfigureAwait(false);
            var folder = FileAccessPolicy.HomeFolderOf(move.UserId);
            var homes = switched == 0 ? 0 : await database.UserHomes
                .Where(home => home.UserId == move.UserId && home.LocationId == move.SourceLocationId && home.Folder == move.SourceFolder)
                .ExecuteUpdateAsync(setters => setters.SetProperty(home => home.LocationId, target.Id).SetProperty(home => home.Folder, folder), CancellationToken.None)
                .ConfigureAwait(false);
            if (homes == 0)
            {
                // Cancelled, or the user was removed, while the folder was being renamed: the copy goes back to staging.
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                Directory.Move(final, staging);
                return false;
            }

            await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
        }

        LogSwitched(move.Id, move.UserId, target.Name);
        return true;
    }

    // A stop between the rename of the copy and the commit leaves the copy in its final place while the home still points at
    // the old folder. The copy is removed so that the move can start again. Only the mark of this move, without its staging folder,
    // tells such a copy: a folder found there otherwise was there before, and may hold the only copy of its files.
    private async Task RemoveUnrecordedSwitchAsync(HomeMove move, StorageLocation target, CancellationToken cancellationToken)
    {
        var final = FinalPathOf(move, target);
        var staging = StagingPathOf(move, target);
        var mark = SwitchMarkOf(staging);
        if (!File.Exists(mark))
        {
            return;
        }

        var isRenamed = !Directory.Exists(staging);
        if (!isRenamed || !Directory.Exists(final) || FileAccessPolicy.HasLinkBelow(target.RootPath, final))
        {
            File.Delete(mark);
            return;
        }

        var switched = await database.UserHomes.AnyAsync(home => home.UserId == move.UserId && home.LocationId == target.Id, cancellationToken).ConfigureAwait(false);
        if (!switched)
        {
            DeleteStaging(final);
        }

        File.Delete(mark);
    }

    private Task SetOldCopyAsideAsync(HomeMove move, StorageLocation source, CancellationToken cancellationToken)
    {
        var home = HomePathOf(move, source);
        string? error = null;
        var kept = false;
        var aside = SetAsidePathOf(move.Id, source);
        var shown = Path.GetRelativePath(source.RootPath, home);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(aside) ?? source.RootPath);
            if (FileAccessPolicy.HasLinkBelow(source.RootPath, aside))
            {
                error = $"The home was moved, but {SetAsideFolder} in {source.Name} is a link: its old folder {shown} was left in place. Remove it on the server.";
            }
            else if (Directory.Exists(home))
            {
                Directory.Move(home, aside);
                kept = true;
            }
            else
            {
                // Set aside by a run that stopped before saving it.
                kept = Directory.Exists(aside);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error = $"The home was moved, but its old folder {shown} in {source.Name} could not be set aside. Remove it on the server.";
            LogSetAsideFailed(exception, move.Id, home);
        }

        var now = timeProvider.GetUtcNow();
        return database.HomeMoves.Where(entry => entry.Id == move.Id && entry.State == HomeMoveState.Switched)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(entry => entry.State, HomeMoveState.Done)
                    .SetProperty(entry => entry.OldCopyKept, kept)
                    .SetProperty(entry => entry.Error, error)
                    .SetProperty(entry => entry.FinishedAt, now),
                cancellationToken);
    }

    private Task FailAsync(Guid moveId, string error, CancellationToken cancellationToken)
    {
        LogFailed(moveId, error);
        var now = timeProvider.GetUtcNow();
        return database.HomeMoves.Where(move => move.Id == moveId && move.State == HomeMoveState.Copying)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(move => move.State, HomeMoveState.Failed).SetProperty(move => move.Error, error).SetProperty(move => move.FinishedAt, now),
                cancellationToken);
    }

    private void DeleteStaging(string staging)
    {
        try
        {
            foreach (var folder in new[] { staging, staging + HomeMoveCopier.PartsSuffix }.Where(Directory.Exists))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The partial copy only takes space in a folder no user can reach. The next attempt of this move empties it first.
            LogStagingNotRemoved(exception, staging);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Home move {MoveId}: the home of user {UserId} now lives in {Location}.")]
    private partial void LogSwitched(Guid moveId, Guid userId, string location);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Home move {MoveId} failed: {Error}")]
    private partial void LogFailed(Guid moveId, string error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Home move {MoveId}: the old folder {Folder} could not be set aside.")]
    private partial void LogSetAsideFailed(Exception exception, Guid moveId, string folder);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Home move {MoveId}: the progress could not be saved.")]
    private partial void LogProgressNotSaved(Exception exception, Guid moveId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The partial copy {Folder} could not be removed.")]
    private partial void LogStagingNotRemoved(Exception exception, string folder);
}

/// <summary>Bytes copied so far, written by the copy and read by the progress saver.</summary>
internal sealed class HomeMoveProgress
{
    private long _bytes;

    public long Bytes => Interlocked.Read(ref _bytes);

    public void Add(long bytes) => Interlocked.Add(ref _bytes, bytes);
}
