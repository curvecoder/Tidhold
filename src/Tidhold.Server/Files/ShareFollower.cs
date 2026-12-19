using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>
/// Keeps shares on their folder when a folder of a home is moved or deleted, through any space (ADR 0009). Paths are compared
/// the way the file system compares names, so that a folder Windows sees as the same one is followed.
/// </summary>
internal sealed class ShareFollower(TidholdDbContext database)
{
    private static StringComparison NameComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Rewrites the path of the shares at or below <paramref name="from"/>.</summary>
    public async Task FollowMoveAsync(Guid ownerId, string from, string to, CancellationToken cancellationToken)
    {
        foreach (var share in await AtOrBelowAsync(ownerId, from, cancellationToken).ConfigureAwait(false))
        {
            share.Path = to + share.Path[from.Length..];
        }

        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Removes the shares at or below a deleted folder, with their grants.</summary>
    public async Task ForgetAsync(Guid ownerId, string deleted, CancellationToken cancellationToken)
    {
        database.Shares.RemoveRange(await AtOrBelowAsync(ownerId, deleted, cancellationToken).ConfigureAwait(false));
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<List<Share>> AtOrBelowAsync(Guid ownerId, string folder, CancellationToken cancellationToken)
    {
        // A user owns few shares; comparing in memory keeps the file system's rule in one place instead of in SQL collations.
        var owned = await database.Shares.Where(share => share.OwnerId == ownerId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. owned.Where(share => IsAtOrBelow(share.Path, folder))];
    }

    private static bool IsAtOrBelow(string path, string folder) =>
        string.Equals(path, folder, NameComparison) || path.StartsWith(folder + "/", NameComparison);
}
