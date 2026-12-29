using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;
using Tidhold.Server.Security;

namespace Tidhold.Server.Links;

/// <summary>Finds the link a visitor's token opens and counts its downloads.</summary>
internal sealed class PublicLinkReader(TidholdDbContext database, TimeProvider clock)
{
    /// <summary>
    /// The link, or nothing when the token is unknown or malformed, the link expired, its owner is disabled or the server is in
    /// lockdown, which suspends every link without deleting it (ADR 0040).
    /// </summary>
    public async Task<PublicLink?> FindAsync(string token, CancellationToken cancellationToken)
    {
        if (RandomToken.HashOf(token) is not { } hash)
        {
            return null;
        }

        return await OpenLinks()
            .Where(link => link.TokenHash == hash)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Whether a link found earlier would still be found, for the same entry.</summary>
    public Task<bool> IsStillOpenAsync(PublicLink found, CancellationToken cancellationToken) =>
        OpenLinks().AnyAsync(link => link.Id == found.Id && link.Path == found.Path, cancellationToken);

    private IQueryable<PublicLink> OpenLinks()
    {
        var now = clock.GetUtcNow();
        return database.PublicLinks.AsNoTracking()
            .Where(link => link.ExpiresAt > now && database.Users.Any(user => user.Id == link.OwnerId && !user.IsDisabled) && !database.Lockdowns.Any());
    }

    /// <summary>Counts one download, and false when the limit is reached. One statement, so that parallel downloads cannot pass it.</summary>
    public async Task<bool> TryCountDownloadAsync(Guid linkId, CancellationToken cancellationToken) =>
        await database.PublicLinks
            .Where(link => link.Id == linkId && (link.DownloadLimit == null || link.Downloads < link.DownloadLimit))
            .ExecuteUpdateAsync(setters => setters.SetProperty(link => link.Downloads, link => link.Downloads + 1), cancellationToken)
            .ConfigureAwait(false) == 1;
}
