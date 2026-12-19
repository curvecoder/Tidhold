using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>The spaces a path can be resolved in. T3 has only the user's own home; shares come with T5.</summary>
internal enum FileSpace
{
    Home,
}

/// <summary>Why a path was not resolved.</summary>
internal enum FileAccessRefusal
{
    /// <summary>The disk or share of the location cannot be reached.</summary>
    LocationUnavailable,

    /// <summary>A folder of the path is a link, which could lead outside the space.</summary>
    LinkInPath,
}

/// <summary>A path the user may use, resolved on the server's disk.</summary>
/// <param name="UserId">User the grant was given to.</param>
/// <param name="LocationRootPath">Folder of the storage location that holds the space; uploads are staged there.</param>
/// <param name="RootPath">Full path of the space's folder.</param>
/// <param name="FullPath">Full path of the requested entry, inside <paramref name="RootPath"/>; it may not exist yet.</param>
internal sealed record FileAccessGrant(Guid UserId, string LocationRootPath, string RootPath, string FullPath);

/// <summary>Either a grant or the reason for a refusal.</summary>
internal sealed record FileAccessDecision(FileAccessGrant? Grant, FileAccessRefusal? Refusal)
{
    public static FileAccessDecision Refuse(FileAccessRefusal refusal) => new(null, refusal);
}

/// <summary>
/// The only code that turns a user, a space and a relative path into a path on disk (ADR 0008). Every file endpoint goes
/// through it, so the rules below cannot be skipped by one forgotten call site.
/// </summary>
internal sealed class FileAccessPolicy(TidholdDbContext database, StorageLocationCatalog catalog, TimeProvider timeProvider)
{
    private const string HomesFolder = "homes";

    /// <summary>Resolves <paramref name="path"/> in a space of <paramref name="userId"/>, creating the user's home on first use.</summary>
    public async Task<FileAccessDecision> AuthorizeAsync(Guid userId, FileSpace space, RelativePath path, CancellationToken cancellationToken)
    {
        if (space != FileSpace.Home)
        {
            throw new ArgumentOutOfRangeException(nameof(space), space, "Only homes exist in this version.");
        }

        var home = await FindOrCreateHomeAsync(userId, cancellationToken).ConfigureAwait(false);
        var location = await database.StorageLocations.AsNoTracking()
            .FirstAsync(entry => entry.Id == home.LocationId, cancellationToken)
            .ConfigureAwait(false);
        if (!StorageLocationCatalog.IsAvailable(location))
        {
            return FileAccessDecision.Refuse(FileAccessRefusal.LocationUnavailable);
        }

        var root = Path.Combine([location.RootPath, .. home.Folder.Split('/')]);

        // Checked before creating the home, so that nothing is ever created through a link.
        if (HasLinkBelow(location.RootPath, root))
        {
            return FileAccessDecision.Refuse(FileAccessRefusal.LinkInPath);
        }

        Directory.CreateDirectory(root);
        var fullPath = Path.Combine([root, .. path.Segments]);
        if (!IsInside(root, fullPath))
        {
            throw new InvalidOperationException($"The path {path} resolved outside its space; RelativePath must have refused it.");
        }

        return HasLinkBelow(location.RootPath, fullPath)
            ? FileAccessDecision.Refuse(FileAccessRefusal.LinkInPath)
            : new FileAccessDecision(new FileAccessGrant(userId, location.RootPath, root, fullPath), null);
    }

    private static bool IsInside(string root, string fullPath)
    {
        var normalized = Path.GetFullPath(fullPath);
        return string.Equals(normalized, root, StringComparison.Ordinal)
            || normalized.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    // A location's own folder may be a mount point or a link chosen by the administrator; below it, Tidhold creates only plain
    // folders and files, so a link there was placed by someone else and may lead out of the space. Each existing component is
    // checked, from the location down to the requested entry.
    private static bool HasLinkBelow(string locationRoot, string fullPath)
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
            Folder = $"{HomesFolder}/{userId.ToString("N", CultureInfo.InvariantCulture)}",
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
            // Two first requests of the same user raced; the home the other one saved is the user's home.
            database.Entry(created).State = EntityState.Detached;
            return await database.UserHomes.AsNoTracking().FirstAsync(home => home.UserId == userId, cancellationToken).ConfigureAwait(false);
        }
    }
}
