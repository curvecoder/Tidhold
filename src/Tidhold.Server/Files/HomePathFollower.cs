using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>
/// Keeps shares and public links on their file or folder when an entry of a home is moved or deleted, through any space
/// (ADRs 0009, 0010 and 0028). Paths are compared the way the file system compares names, so that an entry Windows sees as the
/// same one is followed.
/// </summary>
internal sealed class HomePathFollower(TidholdDbContext database, FileVersionStore versions, FileLockStore locks)
{
    private static StringComparison NameComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Rewrites the path of the shares and links at or below <paramref name="from"/>.</summary>
    public async Task FollowMoveAsync(Guid ownerId, string from, string to, CancellationToken cancellationToken)
    {
        // A lock names a place, not an entry: the client that held it locks the new place again if it needs to (RFC 4918 7.5).
        locks.Forget(ownerId, from);
        foreach (var share in await SharesAtOrBelowAsync(ownerId, from, cancellationToken).ConfigureAwait(false))
        {
            share.Path = to + share.Path[from.Length..];
        }

        foreach (var link in await LinksAtOrBelowAsync(ownerId, from, cancellationToken).ConfigureAwait(false))
        {
            link.Path = to + link.Path[from.Length..];
        }

        // Versions follow their file, so that a renamed file keeps its history (ADR 0028).
        foreach (var version in await VersionsAtOrBelowAsync(ownerId, from, cancellationToken).ConfigureAwait(false))
        {
            version.Path = to + version.Path[from.Length..];
        }

        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Removes the shares, with their grants, the links and the versions at or below an entry that is deleted or replaced.</summary>
    public async Task ForgetAsync(Guid ownerId, string removed, CancellationToken cancellationToken)
    {
        locks.Forget(ownerId, removed);
        database.Shares.RemoveRange(await SharesAtOrBelowAsync(ownerId, removed, cancellationToken).ConfigureAwait(false));
        database.PublicLinks.RemoveRange(await LinksAtOrBelowAsync(ownerId, removed, cancellationToken).ConfigureAwait(false));
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // The versions of a file that is gone must not show on a new file of the same name, which another user may read (ADR 0028).
        var gone = await VersionsAtOrBelowAsync(ownerId, removed, cancellationToken).ConfigureAwait(false);
        if (gone.Count > 0)
        {
            await versions.ForgetAllAsync(gone).ConfigureAwait(false);
        }
    }

    // An account may hold many versions: on Linux, whose names compare exactly, the database picks them; Windows compares in memory.
    private async Task<List<FileVersion>> VersionsAtOrBelowAsync(Guid ownerId, string path, CancellationToken cancellationToken)
    {
        var owned = database.FileVersions.Where(version => version.OwnerId == ownerId);
        if (NameComparison == StringComparison.Ordinal)
        {
            var below = path + "/";
            owned = owned.Where(version => version.Path == path || version.Path.StartsWith(below));
        }

        var found = await owned.ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. found.Where(version => IsAtOrBelow(version.Path, path))];
    }

    // A user owns few shares and links; comparing in memory keeps the file system's rule in one place instead of in SQL collations.
    private async Task<List<Share>> SharesAtOrBelowAsync(Guid ownerId, string path, CancellationToken cancellationToken)
    {
        var owned = await database.Shares.Where(share => share.OwnerId == ownerId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. owned.Where(share => IsAtOrBelow(share.Path, path))];
    }

    private async Task<List<PublicLink>> LinksAtOrBelowAsync(Guid ownerId, string path, CancellationToken cancellationToken)
    {
        var owned = await database.PublicLinks.Where(link => link.OwnerId == ownerId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. owned.Where(link => IsAtOrBelow(link.Path, path))];
    }

    private static bool IsAtOrBelow(string path, string folder) =>
        string.Equals(path, folder, NameComparison) || path.StartsWith(folder + "/", NameComparison);
}
