using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Links;

/// <summary>The page of every public link of an account: the list with expired links, and a new expiry for one link (T43, ADR 0047).</summary>
internal static class PublicLinkOverviewEndpoints
{
    public static async Task<IResult> OverviewAsync(
        HttpContext context, UserManager<TidholdUser> users, TidholdDbContext database, IOptions<PublicLinksOptions> options, TimeProvider clock)
    {
        if (ShareEndpoints.CallerOf(context, users) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        // Expired links are only removed when their owner makes a new link, so their number has no bound of its own. The latest
        // expiries are kept: every link that still works expires after every expired one, so the working links are never cut.
        var maximum = options.Value.MaximumListedLinks;
        var links = await database.PublicLinks.AsNoTracking()
            .Where(link => link.OwnerId == userId)
            .OrderByDescending(link => link.ExpiresAt)
            .Take(maximum + 1)
            .ToListAsync(context.RequestAborted)
            .ConfigureAwait(false);
        var suspended = await database.Lockdowns.AnyAsync(context.RequestAborted).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        var entries = links.Take(maximum)
            .Select(link => new LinkOverviewEntry(
                link.Id,
                link.Path,
                link.Path[(link.Path.LastIndexOf('/') + 1)..],
                link.IsFolder,
                link.CreatedAt,
                link.ExpiresAt,
                link.ExpiresAt <= now,
                link.PasswordHash is not null,
                link.DownloadLimit,
                link.Downloads,
                link.IsDrop,
                link.DropLimitBytes,
                link.DroppedBytes))
            .ToList();
        return TypedResults.Ok(new LinkOverview(entries, links.Count > maximum, suspended));
    }

    /// <summary>
    /// Moves the expiry of a link of the caller, an expired one included, within the same longest lifetime as a new link. A link of
    /// another account answers as an unknown one. A link whose file or folder is gone stays as it is.
    /// </summary>
    public static async Task<IResult> ExtendAsync(
        HttpContext context,
        Guid id,
        LinkExpiryChange change,
        UserManager<TidholdUser> users,
        TidholdDbContext database,
        PublicLinkVisit visit,
        IOptions<PublicLinksOptions> options,
        TimeProvider clock)
    {
        if (ShareEndpoints.CallerOf(context, users) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        var now = clock.GetUtcNow();
        if (PublicLinkEndpoints.ExpiryRefusal(change.ExpiresAt, options.Value, now) is { } refusal)
        {
            return refusal;
        }

        var link = await database.PublicLinks.FirstOrDefaultAsync(entry => entry.Id == id && entry.OwnerId == userId, context.RequestAborted).ConfigureAwait(false);
        if (link is null)
        {
            return PublicLinkEndpoints.NoSuchLink();
        }

        // An expired link does not count against the links allowed. Opening it again must not go beyond them.
        if (link.ExpiresAt <= now
            && await database.PublicLinks.CountAsync(entry => entry.OwnerId == userId && entry.ExpiresAt > now, context.RequestAborted).ConfigureAwait(false) >= options.Value.MaximumLinksPerUser)
        {
            return PublicLinkEndpoints.TooManyLinks();
        }

        if (!await TargetExistsAsync(context, visit, link).ConfigureAwait(false))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "The file or folder of this link no longer exists. Make a new link instead.");
        }

        // Stored in UTC like a new link's expiry: dates are compared as numbers of the clock time they carry.
        link.ExpiresAt = change.ExpiresAt.ToUniversalTime();
        // The owner is told again before the new expiry (ADR 0034).
        link.ExpiryNoticeAt = null;
        await database.SaveChangesAsync(context.RequestAborted).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    // A file or folder deleted through Tidhold takes its links with it (ADR 0010). One removed on the disk directly leaves a link
    // that opens nothing, and a longer life would not change that.
    private static async Task<bool> TargetExistsAsync(HttpContext context, PublicLinkVisit visit, PublicLink link)
    {
        var (target, _) = await visit.ResolveAsync(context, link, path: null).ConfigureAwait(false);
        return target is { } grant && (link.IsFolder ? Directory.Exists(grant.FullPath) : File.Exists(grant.FullPath));
    }
}
