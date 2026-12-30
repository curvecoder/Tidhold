using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Accounts;
using Tidhold.Server.Activity;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Administration;

/// <summary>
/// Deletes accounts and sets their home and trash aside under <c>deleted/&lt;record&gt;</c> of each storage location, until an
/// administrator removes them (ADR 0020).
/// </summary>
internal sealed partial class AccountDeletionService(
    TidholdDbContext database,
    UserManager<TidholdUser> users,
    HomeWriteLeases leases,
    StorageQuotaService quotas,
    LastAdministratorCheck lastAdministrator,
    ShareEndRecorder ends,
    SessionRevocations revocations,
    TimeProvider timeProvider,
    ILogger<AccountDeletionService> logger)
{
    /// <summary>Folder of each storage location that holds the files of deleted accounts.</summary>
    public const string Folder = "deleted";

    private const string HomePart = "home";
    private const string TrashPart = "trash";

    public async Task<IResult> DeleteAsync(HttpContext context, Guid id)
    {
        var cancellationToken = context.RequestAborted;
        if (await users.FindByIdAsync(id.ToString()).ConfigureAwait(false) is not { } user)
        {
            return TypedResults.NotFound();
        }

        if (string.Equals(users.GetUserId(context.User), user.Id.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            return Conflict("Administrators cannot delete their own account.");
        }

        var locations = await database.StorageLocations.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var home = await database.UserHomes.AsNoTracking().FirstOrDefaultAsync(entry => entry.UserId == id, cancellationToken).ConfigureAwait(false);
        if (await WhyNotDeletableAsync(id, home, locations, cancellationToken).ConfigureAwait(false) is { } reason)
        {
            return Conflict(reason);
        }

        try
        {
            // An upload authorised before the deletion would otherwise publish its file into the folder being set aside. A
            // request given up during this wait still has its block to end.
            await leases.BlockAsync(id, cancellationToken).ConfigureAwait(false);

            // Read and checked again under the block: a move that ran meanwhile put the home in another location, and one queued
            // meanwhile would copy a home that is being set aside.
            locations = await database.StorageLocations.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
            home = await database.UserHomes.AsNoTracking().FirstOrDefaultAsync(entry => entry.UserId == id, cancellationToken).ConfigureAwait(false);
            if (await WhyNotDeletableAsync(id, home, locations, cancellationToken).ConfigureAwait(false) is { } change)
            {
                return Conflict(change);
            }

            var size = locations.Where(StorageLocationCatalog.IsAvailable).Sum(location => SizeInPlace(location, home, id, cancellationToken));
            var account = RecordOf(user, home, size, context.User.Identity?.Name ?? string.Empty);
            var shares = await ends.ReadOwnedAsync(user.Id).ConfigureAwait(false);
            if (await DeleteRowsAsync(user, account).ConfigureAwait(false) is { } failure)
            {
                return failure;
            }

            await ends.RecordDeletedAsync(shares, actorId: null, ownerIsGone: true).ConfigureAwait(false);
            quotas.Forget(user.Id);
            LogDeleted(user.UserName, account.Id);
            TrySetAside(account, locations);
            return TypedResults.NoContent();
        }
        finally
        {
            leases.Unblock(id);
        }
    }

    private DeletedAccount RecordOf(TidholdUser user, UserHome? home, long size, string deletedBy) => new()
    {
        Id = Guid.NewGuid(),
        UserId = user.Id,
        UserName = user.UserName ?? string.Empty,
        DisplayName = user.DisplayName,
        LocationId = home?.LocationId,
        SizeBytes = size,
        DeletedBy = deletedBy,
        DeletedAt = timeProvider.GetUtcNow(),
    };

    public async Task<IResult> ListAsync(CancellationToken cancellationToken)
    {
        var locations = await database.StorageLocations.AsNoTracking()
            .ToDictionaryAsync(location => location.Id, location => location.Name, cancellationToken)
            .ConfigureAwait(false);
        var accounts = await database.DeletedAccounts.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return TypedResults.Ok(new DeletedAccountListing([.. accounts
            .OrderByDescending(account => account.DeletedAt)
            .Select(account => new DeletedAccountSummary(
                account.Id,
                account.UserName,
                account.DisplayName,
                account.LocationId is { } location ? locations.GetValueOrDefault(location) : null,
                account.SizeBytes,
                account.DeletedBy,
                account.DeletedAt))]));
    }

    public async Task<IResult> RemoveFilesAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await database.DeletedAccounts.FindAsync([id], cancellationToken).ConfigureAwait(false) is not { } account)
        {
            return TypedResults.NotFound();
        }

        // Its trash may be on any location: one that cannot be reached could keep files that nothing would list afterwards.
        var locations = await database.StorageLocations.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        if (locations.Find(location => !StorageLocationCatalog.IsAvailable(location)) is { } offline)
        {
            return Conflict($"The storage location {offline.Name} cannot be reached: nothing was removed.");
        }

        foreach (var location in locations)
        {
            try
            {
                // A stop may have come between the deletion of the account and the renames: they are finished first.
                SetAside(account, location);
                RemoveRecordFolder(location, account.Id);
            }
            catch (LinkOnTheWayException)
            {
                return Conflict($"A link is on the way to the files of this account in {location.Name}: an operator must look at it.");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                LogRemovalFailed(exception, account.UserName, location.RootPath);
                return Conflict("Some files of this account could not be removed: the server log names them. Try again later.");
            }
        }

        database.DeletedAccounts.Remove(account);
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// Whether the location <paramref name="locationRoot"/> holds files of a deleted account, set aside or not yet: its trash, or
    /// the folder its files were set aside in.
    /// </summary>
    public static bool HoldsFilesOf(string locationRoot, Guid record, Guid userId) =>
        Directory.Exists(RecordFolder(locationRoot, record)) || Directory.Exists(TrashStore.OwnerFolderOf(locationRoot, userId));

    // The rows go first and the folders are renamed after: a stop in between leaves the entry with the files in their place,
    // which RemoveFilesAsync finishes, instead of a live account whose files were set aside.
    private async Task<IResult?> DeleteRowsAsync(TidholdUser user, DeletedAccount account)
    {
        // A client that leaves must not stop the deletion halfway.
        var transaction = await database.Database.BeginTransactionAsync(CancellationToken.None).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            // Checked in the transaction that deletes, so that two deletions at once cannot both see another administrator (ADR 0036).
            if (await lastAdministrator.IsLastActiveAdministratorAsync(user.Id, CancellationToken.None).ConfigureAwait(false))
            {
                return LastAdministratorCheck.Refusal();
            }

            database.DeletedAccounts.Add(account);
            await database.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
            var result = await users.DeleteAsync(user).ConfigureAwait(false);
            if (!result.Succeeded)
            {
                return TypedResults.ValidationProblem(IdentityErrors.ToDictionary(result));
            }

            await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
            revocations.Record(timeProvider.GetUtcNow());
            return null;
        }
    }

    private void TrySetAside(DeletedAccount account, IEnumerable<StorageLocation> locations)
    {
        foreach (var location in locations.Where(StorageLocationCatalog.IsAvailable))
        {
            try
            {
                SetAside(account, location);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // The account is gone either way: its files stay in their place and the removal by an administrator takes them there.
                LogSetAsideFailed(exception, account.UserName, location.RootPath);
            }
        }
    }

    /// <summary>What keeps the account <paramref name="userId"/> from being deleted now, or null when nothing does.</summary>
    private async Task<string?> WhyNotDeletableAsync(Guid userId, UserHome? home, List<StorageLocation> locations, CancellationToken cancellationToken)
    {
        if (await HasActiveMoveAsync(userId, cancellationToken).ConfigureAwait(false))
        {
            return "A move of this account's home is under way: wait for its end or cancel it.";
        }

        if (home is not null && !locations.Exists(location => location.Id == home.LocationId && StorageLocationCatalog.IsAvailable(location)))
        {
            return "The storage location of this account's home cannot be reached: nothing was deleted.";
        }

        // The trash rows go with the account: files on a disk that cannot be reached would then belong to nobody.
        // Versions of files are kept in the trash folders too, and leave with them.
        var trashLocations = await database.TrashItems.Where(item => item.OwnerId == userId)
            .Select(item => item.LocationId)
            .Union(database.FileVersions.Where(version => version.OwnerId == userId).Select(version => version.LocationId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return locations.Find(location => trashLocations.Contains(location.Id) && !StorageLocationCatalog.IsAvailable(location)) is { } offline
            ? $"Part of this account's trash is in {offline.Name}, which cannot be reached: nothing was deleted."
            : null;
    }

    private Task<bool> HasActiveMoveAsync(Guid userId, CancellationToken cancellationToken) =>
        database.HomeMoves.AnyAsync(move => move.UserId == userId && move.State <= HomeMove.LastActiveState, cancellationToken);

    private static long SizeInPlace(StorageLocation location, UserHome? home, Guid userId, CancellationToken cancellationToken)
    {
        var trash = FolderSize.Measure(TrashStore.OwnerFolderOf(location.RootPath, userId), cancellationToken);
        return home?.LocationId == location.Id ? trash + FolderSize.Measure(InLocation(location.RootPath, home.Folder), cancellationToken) : trash;
    }

    private static string InLocation(string root, string folder) => Path.Combine([root, .. folder.Split('/')]);

    /// <summary>Moves the account's home and trash of <paramref name="location"/> under its record. What is already moved stays.</summary>
    private static void SetAside(DeletedAccount account, StorageLocation location)
    {
        if (account.LocationId == location.Id)
        {
            MoveUnder(location.RootPath, InLocation(location.RootPath, FileAccessPolicy.HomeFolderOf(account.UserId)), account.Id, HomePart);
        }

        MoveUnder(location.RootPath, TrashStore.OwnerFolderOf(location.RootPath, account.UserId), account.Id, TrashPart);
    }

    private static void MoveUnder(string root, string source, Guid record, string part)
    {
        if (!Directory.Exists(source))
        {
            return;
        }

        var recordFolder = RecordFolder(root, record);

        // A link on either path would move the files out of the location, or set aside what a link points at.
        if (FileAccessPolicy.HasLinkBelow(root, source) || FileAccessPolicy.HasLinkBelow(root, recordFolder))
        {
            throw new LinkOnTheWayException(source);
        }

        Directory.CreateDirectory(recordFolder);
        Directory.Move(source, Path.Combine(recordFolder, part));
    }

    private static void RemoveRecordFolder(StorageLocation location, Guid record)
    {
        var folder = RecordFolder(location.RootPath, record);
        if (!Directory.Exists(folder))
        {
            return;
        }

        // A link on the way would make the recursive delete remove what it points at.
        if (FileAccessPolicy.HasLinkBelow(location.RootPath, folder))
        {
            throw new LinkOnTheWayException(folder);
        }

        FolderTreeRemover.Delete(folder);
    }

    private static string RecordFolder(string locationRoot, Guid record) =>
        Path.Combine(locationRoot, Folder, record.ToString("N", CultureInfo.InvariantCulture));

    private static ProblemHttpResult Conflict(string detail) => TypedResults.Problem(detail, statusCode: StatusCodes.Status409Conflict);

    [LoggerMessage(Level = LogLevel.Information, Message = "The account {UserName} was deleted. Its files are kept as {Record}.")]
    private partial void LogDeleted(string? userName, Guid record);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The files of the deleted account {UserName} could not be set aside in {Location}. They stay in place until an administrator removes them.")]
    private partial void LogSetAsideFailed(Exception exception, string userName, string location);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The files of the deleted account {UserName} could not be removed from {Folder}.")]
    private partial void LogRemovalFailed(Exception exception, string userName, string folder);

    /// <summary>A link lies on the way to the files of a deleted account. An operator has to look at it.</summary>
    private sealed class LinkOnTheWayException(string folder) : IOException($"A link is on the way to {folder}.");
}
