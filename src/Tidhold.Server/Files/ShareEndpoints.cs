using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>Creating and removing shares, and the lists of shares (ADR 0009).</summary>
internal static class ShareEndpoints
{
    public static async Task<IResult> CreateAsync(HttpContext context, ShareRequest request, FileRequestResolver resolver, HomePathFollower follower, TidholdDbContext database, TimeProvider clock)
    {
        // The folder must be one of the caller's home: the share query parameter is not honoured here.
        if (context.Request.Query.ContainsKey("share"))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Only a folder of your home can be shared.");
        }

        var (grant, relative, failure) = await resolver.ResolveAsync(context, request.Path, SpaceAccess.Owner).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        using var held = await follower.HoldAsync(grant.OwnerId, context.RequestAborted).ConfigureAwait(false);
        if (relative.IsRoot || File.Exists(grant.FullPath))
        {
            return TypedResults.Problem("Share a folder of your home. A single file goes through a public link.", statusCode: StatusCodes.Status409Conflict, title: "This cannot be shared.");
        }

        if (!Directory.Exists(grant.FullPath))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "This folder does not exist.");
        }

        var existing = await database.Shares.AsNoTracking()
            .FirstOrDefaultAsync(share => share.OwnerId == grant.OwnerId && share.Path == relative.Value, context.RequestAborted)
            .ConfigureAwait(false);
        if (existing is not null)
        {
            return TypedResults.Ok(new ShareCreated(existing.Id));
        }

        var created = new Share { Id = Guid.NewGuid(), OwnerId = grant.OwnerId, Path = relative.Value, CreatedAt = clock.GetUtcNow() };
        database.Shares.Add(created);
        try
        {
            await database.SaveChangesAsync(context.RequestAborted).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (ConstraintViolation.IsUniqueViolation(exception))
        {
            // Two requests shared the same folder at once. The other one's share is the share.
            var winner = await database.Shares.AsNoTracking().FirstAsync(share => share.OwnerId == grant.OwnerId && share.Path == relative.Value, context.RequestAborted).ConfigureAwait(false);
            return TypedResults.Ok(new ShareCreated(winner.Id));
        }

        return TypedResults.Created($"/api/shares/{created.Id}", new ShareCreated(created.Id));
    }

    public static async Task<IResult> OwnedAsync(HttpContext context, UserManager<TidholdUser> users, ShareCatalog catalog) =>
        CallerOf(context, users) is { } userId
            ? TypedResults.Ok(await catalog.OwnedAsync(userId, context.RequestAborted).ConfigureAwait(false))
            : TypedResults.Unauthorized();

    public static async Task<IResult> IncomingAsync(HttpContext context, UserManager<TidholdUser> users, ShareCatalog catalog) =>
        CallerOf(context, users) is { } userId
            ? TypedResults.Ok(await catalog.IncomingAsync(userId, context.RequestAborted).ConfigureAwait(false))
            : TypedResults.Unauthorized();

    public static async Task<IResult> DescribeAsync(HttpContext context, Guid id, UserManager<TidholdUser> users, ShareAccessReader access, ShareCatalog catalog)
    {
        var (opened, refusal) = await OpenAsync(context, id, SpaceAccess.Manage, users, access).ConfigureAwait(false);
        if (opened is null)
        {
            return refusal ?? TypedResults.NotFound();
        }

        // Where the folder sits in the owner's home is the owner's business. Managers see its name only.
        var summary = await catalog.DescribeAsync(id, context.RequestAborted).ConfigureAwait(false);
        if (summary is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "This share cannot be opened.");
        }

        return TypedResults.Ok(opened.Access == SpaceAccess.Owner ? summary : summary with { Path = summary.Name });
    }

    public static async Task<IResult> DeleteAsync(HttpContext context, Guid id, UserManager<TidholdUser> users, ShareAccessReader access, TidholdDbContext database, FileLockStore locks)
    {
        var refusal = await RequireAsync(context, id, SpaceAccess.Owner, users, access).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        // Removing a share removes its grants and leaves the folder and its files where they are. What the accounts it was
        // shared with had locked there no longer blocks the owner.
        var shared = await database.Shares.Where(share => share.Id == id).Select(share => new { share.OwnerId, share.Path }).FirstOrDefaultAsync(context.RequestAborted).ConfigureAwait(false);
        await database.Shares.Where(share => share.Id == id).ExecuteDeleteAsync(context.RequestAborted).ConfigureAwait(false);
        if (shared is not null)
        {
            locks.ForgetOthers(shared.OwnerId, shared.Path);
        }

        return TypedResults.NoContent();
    }

    /// <summary>Nothing when the caller may act on the share with <paramref name="required"/>. Otherwise 401, 404 or 403.</summary>
    public static async Task<IResult?> RequireAsync(HttpContext context, Guid shareId, SpaceAccess required, UserManager<TidholdUser> users, ShareAccessReader access) =>
        (await OpenAsync(context, shareId, required, users, access).ConfigureAwait(false)).Refusal;

    /// <summary>The share as the caller may act on it with <paramref name="required"/>, or the answer that refuses it.</summary>
    public static async Task<(OpenedShare? Share, IResult? Refusal)> OpenAsync(
        HttpContext context, Guid shareId, SpaceAccess required, UserManager<TidholdUser> users, ShareAccessReader access)
    {
        if (CallerOf(context, users) is not { } userId)
        {
            return (null, TypedResults.Unauthorized());
        }

        var opened = await access.FindAsync(userId, shareId, context.RequestAborted).ConfigureAwait(false);
        if (opened is null)
        {
            return (null, TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "This share cannot be opened."));
        }

        return opened.Access < required ? (null, NotAllowed("Your right on this share does not allow this change.")) : (opened, null);
    }

    public static IResult NotAllowed(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status403Forbidden, title: "This change is not allowed.");

    public static Guid? CallerOf(HttpContext context, UserManager<TidholdUser> users) =>
        Guid.TryParse(users.GetUserId(context.User), out var userId) ? userId : null;
}
