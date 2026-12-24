using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>
/// The space a path is resolved in: the user's own home, one folder of it (an app password limited to it, ADR 0044), or a share
/// they were given (ADR 0009).
/// </summary>
/// <param name="ShareId">Share to open. None for the user's home.</param>
/// <param name="Folder">Folder of the home that is the top of the space, as a path from the home. None for the whole home.</param>
internal readonly record struct FileSpace(Guid? ShareId, string? Folder = null)
{
    public static FileSpace Home => default;

    public static FileSpace Share(Guid shareId) => new(shareId);

    /// <summary>One folder of the user's home, whose entries are resolved below it as those of a share are.</summary>
    public static FileSpace HomeFolder(string folder) => new(null, folder);
}

/// <summary>What a user may do in a space. Each level includes the ones before it.</summary>
internal enum SpaceAccess
{
    Read = 1,
    Write = 2,
    Manage = 3,
    Owner = 4,
}

/// <summary>Why a path was not resolved.</summary>
internal enum FileAccessRefusal
{
    /// <summary>The disk or share of the location cannot be reached.</summary>
    LocationUnavailable,

    /// <summary>A folder of the path is a link, which could lead outside the space.</summary>
    LinkInPath,

    /// <summary>The share does not exist, is not given to the user, its owner is disabled or its folder is gone.</summary>
    SpaceNotFound,

    /// <summary>The user may open the space but not do what the request asks.</summary>
    AccessTooLow,

    /// <summary>The home that holds the space is being moved to another location. It is read-only until the move ends.</summary>
    HomeBeingMoved,
}

/// <summary>A path the user may use, resolved on the server's disk.</summary>
/// <param name="UserId">User the grant was given to.</param>
/// <param name="OwnerId">Owner of the home that holds the space: the user for a home, the share's owner for a share.</param>
/// <param name="SpaceFolder">Folder of the space relative to the owner's home: empty for a home, the share's path otherwise.</param>
/// <param name="Access">What the user may do in the space.</param>
/// <param name="LocationRootPath">Folder of the storage location that holds the space. Uploads are staged there.</param>
/// <param name="RootPath">Full path of the space's folder.</param>
/// <param name="FullPath">Full path of the requested entry, inside <paramref name="RootPath"/>. It may not exist yet.</param>
internal sealed record FileAccessGrant(
    Guid UserId,
    Guid OwnerId,
    string SpaceFolder,
    SpaceAccess Access,
    Guid LocationId,
    string LocationRootPath,
    string RootPath,
    string FullPath)
{
    /// <summary>Path of the requested entry relative to the owner's home, as shares store it.</summary>
    public string HomePathOf(RelativePath path)
    {
        if (SpaceFolder.Length == 0)
        {
            return path.Value;
        }

        return path.IsRoot ? SpaceFolder : $"{SpaceFolder}/{path.Value}";
    }
}

/// <summary>Either a grant or the reason for a refusal.</summary>
internal sealed record FileAccessDecision(FileAccessGrant? Grant, FileAccessRefusal? Refusal)
{
    public static FileAccessDecision Refuse(FileAccessRefusal refusal) => new(null, refusal);
}

/// <summary>
/// The only code that turns a user, a space and a relative path into a path on disk (ADR 0008). Every file endpoint goes
/// through it, so the rules below cannot be skipped by one forgotten call site.
/// </summary>
internal sealed class FileAccessPolicy(TidholdDbContext database, StorageLocationCatalog catalog, ShareAccessReader shares, TimeProvider timeProvider)
{
    /// <summary>Folder of a location that holds the homes, one folder per user.</summary>
    public const string HomesFolder = "homes";

    /// <summary>
    /// Resolves <paramref name="path"/> in a space <paramref name="userId"/> may open with at least <paramref name="required"/>,
    /// creating the user's home on first use.
    /// </summary>
    public async Task<FileAccessDecision> AuthorizeAsync(Guid userId, FileSpace space, RelativePath path, SpaceAccess required, CancellationToken cancellationToken)
    {
        // A folder of the home is checked below like a share's folder: inside the home, without a link, and existing.
        var (ownerId, spaceFolder, access) = (userId, space.Folder ?? string.Empty, SpaceAccess.Owner);
        if (space.ShareId is { } shareId)
        {
            if (await shares.FindAsync(userId, shareId, cancellationToken).ConfigureAwait(false) is not { } opened)
            {
                return FileAccessDecision.Refuse(FileAccessRefusal.SpaceNotFound);
            }

            (ownerId, spaceFolder, access) = (opened.Share.OwnerId, opened.Share.Path, opened.Access);
        }

        if (access < required)
        {
            return FileAccessDecision.Refuse(FileAccessRefusal.AccessTooLow);
        }

        // Reads go on during a move. A write could land in the old folder after it was copied and be lost (ADR 0013).
        if (required >= SpaceAccess.Write && await IsHomeBeingMovedAsync(ownerId, cancellationToken).ConfigureAwait(false))
        {
            return FileAccessDecision.Refuse(FileAccessRefusal.HomeBeingMoved);
        }

        return await ResolveInHomeAsync(userId, ownerId, spaceFolder, access, path, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether a move of the home of <paramref name="ownerId"/> has started and not ended (ADR 0013).</summary>
    public Task<bool> IsHomeBeingMovedAsync(Guid ownerId, CancellationToken cancellationToken) =>
        database.HomeMoves.AnyAsync(move => move.UserId == ownerId && move.State <= HomeMove.LastActiveState, cancellationToken);

    /// <summary>
    /// Resolves <paramref name="path"/> below the folder a public link opens, read-only (ADR 0010). The caller has checked the
    /// link and its owner. The same rules as for users apply below it.
    /// </summary>
    public Task<FileAccessDecision> ResolveForLinkAsync(Guid ownerId, string linkFolder, RelativePath path, CancellationToken cancellationToken) =>
        ResolveInHomeAsync(ownerId, ownerId, linkFolder, SpaceAccess.Read, path, cancellationToken);

    private async Task<FileAccessDecision> ResolveInHomeAsync(
        Guid userId, Guid ownerId, string spaceFolder, SpaceAccess access, RelativePath path, CancellationToken cancellationToken)
    {
        var home = await FindOrCreateHomeAsync(ownerId, cancellationToken).ConfigureAwait(false);
        var location = await database.StorageLocations.AsNoTracking()
            .FirstAsync(entry => entry.Id == home.LocationId, cancellationToken)
            .ConfigureAwait(false);
        if (!StorageLocationCatalog.IsAvailable(location))
        {
            return FileAccessDecision.Refuse(FileAccessRefusal.LocationUnavailable);
        }

        var homeRoot = Path.Combine([location.RootPath, .. home.Folder.Split('/')]);

        // Checked before creating the home, so that nothing is ever created through a link.
        if (HasLinkBelow(location.RootPath, homeRoot))
        {
            return FileAccessDecision.Refuse(FileAccessRefusal.LinkInPath);
        }

        Directory.CreateDirectory(homeRoot);
        var root = spaceFolder.Length == 0 ? homeRoot : Path.Combine([homeRoot, .. spaceFolder.Split('/')]);
        if (!IsInside(homeRoot, root) || HasLinkBelow(location.RootPath, root))
        {
            return FileAccessDecision.Refuse(FileAccessRefusal.LinkInPath);
        }

        if (!Directory.Exists(root))
        {
            return FileAccessDecision.Refuse(FileAccessRefusal.SpaceNotFound);
        }

        var fullPath = Path.Combine([root, .. path.Segments]);
        if (!IsInside(root, fullPath))
        {
            throw new InvalidOperationException($"The path {path} resolved outside its space. RelativePath must have refused it.");
        }

        return HasLinkBelow(location.RootPath, fullPath)
            ? FileAccessDecision.Refuse(FileAccessRefusal.LinkInPath)
            : new FileAccessDecision(new FileAccessGrant(userId, ownerId, spaceFolder, access, location.Id, location.RootPath, root, fullPath), null);
    }

    private static bool IsInside(string root, string fullPath)
    {
        var normalized = Path.GetFullPath(fullPath);
        return string.Equals(normalized, root, StringComparison.Ordinal)
            || normalized.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    // A location's own folder may be a mount point or a link chosen by the administrator. Below it, Tidhold creates only plain
    // folders and files, so a link there was placed by someone else and may lead out of the space. Each existing component is
    // checked, from the location down to the requested entry.
    public static bool HasLinkBelow(string locationRoot, string fullPath)
    {
        var current = locationRoot;
        foreach (var segment in Path.GetRelativePath(locationRoot, fullPath).Split(Path.DirectorySeparatorChar))
        {
            current = Path.Combine(current, segment);
            FileSystemInfo entry = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (!entry.Exists)
            {
                return false;
            }

            if (entry.LinkTarget is not null || entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Folder of a user's home relative to the location that holds it.</summary>
    public static string HomeFolderOf(Guid userId) => $"{HomesFolder}/{userId.ToString("N", CultureInfo.InvariantCulture)}";

    private async Task<UserHome> FindOrCreateHomeAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await database.UserHomes.AsNoTracking().FirstOrDefaultAsync(home => home.UserId == userId, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            return existing;
        }

        var location = await catalog.GetDefaultAsync(cancellationToken).ConfigureAwait(false);
        var created = new UserHome
        {
            UserId = userId,
            LocationId = location.Id,
            Folder = HomeFolderOf(userId),
            CreatedAt = timeProvider.GetUtcNow(),
        };
        database.UserHomes.Add(created);
        try
        {
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return created;
        }
        catch (DbUpdateException exception) when (ConstraintViolation.IsUniqueViolation(exception))
        {
            // Two first requests of the same user raced. The home the other one saved is the user's home.
            database.Entry(created).State = EntityState.Detached;
            return await database.UserHomes.AsNoTracking().FirstAsync(home => home.UserId == userId, cancellationToken).ConfigureAwait(false);
        }
    }
}
