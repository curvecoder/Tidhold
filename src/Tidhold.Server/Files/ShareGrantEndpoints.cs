using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Activity;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>
/// Giving and taking back rights on a share (ADR 0009). The owner changes any right. A manager changes the rights below manage
/// and gives rights up to manage, but never to themselves, so that leaving a group still takes their access away.
/// </summary>
internal static class ShareGrantEndpoints
{
    public static async Task<IResult> GrantAsync(
        HttpContext context,
        Guid id,
        GrantRequest request,
        UserManager<TidholdUser> users,
        ShareAccessReader access,
        TidholdDbContext database,
        TimeProvider clock,
        FileLockStore locks,
        ActivityRecorder activity)
    {
        var (opened, refusal) = await ShareEndpoints.OpenAsync(context, id, SpaceAccess.Manage, users, access).ConfigureAwait(false);
        if (opened is null)
        {
            return refusal ?? TypedResults.NotFound();
        }

        if (ShareRightText.Parse(request.Right) is not { } right)
        {
            return Invalid("The right must be read, write or manage.");
        }

        var callerId = opened.Access == SpaceAccess.Owner ? opened.Share.OwnerId : ShareEndpoints.CallerOf(context, users);
        var (userId, groupId, problem) = await FindGranteeAsync(request, opened.Share.OwnerId, callerId, database, context.RequestAborted).ConfigureAwait(false);
        if (problem is not null)
        {
            return problem;
        }

        var grant = await database.ShareGrants
            .FirstOrDefaultAsync(entry => entry.ShareId == id && entry.UserId == userId && entry.GroupId == groupId, context.RequestAborted)
            .ConfigureAwait(false);
        if (grant is not null && !MayChange(opened, grant))
        {
            return ShareEndpoints.NotAllowed("Only the owner changes the right of another manager.");
        }

        if (grant is null)
        {
            database.ShareGrants.Add(new ShareGrant { Id = Guid.NewGuid(), ShareId = id, UserId = userId, GroupId = groupId, Right = right, CreatedAt = clock.GetUtcNow() });

            // Only a new grant is news to its grantees, not a change of right.
            await activity.AddSharedAsync(opened.Share, callerId, userId, groupId, context.RequestAborted).ConfigureAwait(false);
        }
        else
        {
            grant.Right = right;
        }

        var saved = await SaveAsync(id, database, context.RequestAborted).ConfigureAwait(false);
        if (right < ShareRight.Write)
        {
            locks.ForgetOthers(opened.Share.OwnerId, opened.Share.Path);
        }

        return saved;
    }

    public static async Task<IResult> RevokeAsync(
        HttpContext context, Guid id, string kind, Guid granteeId, UserManager<TidholdUser> users, ShareAccessReader access, TidholdDbContext database, FileLockStore locks, ShareEndRecorder ends)
    {
        var (opened, refusal) = await ShareEndpoints.OpenAsync(context, id, SpaceAccess.Manage, users, access).ConfigureAwait(false);
        if (opened is null)
        {
            return refusal ?? TypedResults.NotFound();
        }

        var grant = kind switch
        {
            "user" => await database.ShareGrants.FirstOrDefaultAsync(entry => entry.ShareId == id && entry.UserId == granteeId, context.RequestAborted).ConfigureAwait(false),
            "group" => await database.ShareGrants.FirstOrDefaultAsync(entry => entry.ShareId == id && entry.GroupId == granteeId, context.RequestAborted).ConfigureAwait(false),
            _ => null,
        };
        if (grant is null)
        {
            return NotFound("No such right on this share.");
        }

        if (!MayChange(opened, grant))
        {
            return ShareEndpoints.NotAllowed("Only the owner takes back the right of another manager.");
        }

        var revocation = await ends.ReadRevocationAsync(grant).ConfigureAwait(false);
        database.ShareGrants.Remove(grant);
        var saved = await SaveAsync(id, database, context.RequestAborted).ConfigureAwait(false);
        locks.ForgetOthers(opened.Share.OwnerId, opened.Share.Path);
        if (saved is NoContent && revocation is not null)
        {
            await ends.RecordRevokedAsync(revocation, ShareEndpoints.CallerOf(context, users)).ConfigureAwait(false);
        }

        return saved;
    }

    private static bool MayChange(OpenedShare opened, ShareGrant grant) => opened.Access == SpaceAccess.Owner || grant.Right < ShareRight.Manage;

    private static async Task<IResult> SaveAsync(Guid shareId, TidholdDbContext database, CancellationToken cancellationToken)
    {
        try
        {
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return TypedResults.NoContent();
        }
        catch (DbUpdateException exception) when (ConstraintViolation.IsUniqueViolation(exception))
        {
            // Either the owner deleted the share meanwhile (its foreign key fails) or someone gave the same right at once.
            return await database.Shares.AnyAsync(share => share.Id == shareId, cancellationToken).ConfigureAwait(false)
                ? TypedResults.Problem("Someone changed this share at the same moment. Reload it and try again.", statusCode: StatusCodes.Status409Conflict, title: "The share changed meanwhile.")
                : NotFound("This share cannot be opened.");
        }
        catch (DbUpdateConcurrencyException)
        {
            // The right was taken back by someone else between reading it and saving the change.
            return NotFound("No such right on this share.");
        }
    }

    private static async Task<(Guid? UserId, Guid? GroupId, IResult? Problem)> FindGranteeAsync(
        GrantRequest request, Guid ownerId, Guid? callerId, TidholdDbContext database, CancellationToken cancellationToken)
    {
        switch (request.Kind)
        {
            case "user" when request.Id == ownerId:
                return (null, null, Invalid("The owner of a share holds every right on it already."));
            case "user" when request.Id == callerId:
                return (null, null, Invalid("You cannot change your own right. Ask the owner."));
            case "user":
                // A disabled account is answered like an active one, so that this route cannot tell which accounts are disabled.
                // A disabled account cannot sign in, so its grant gives nothing.
                // A service account has no files and is answered as unknown, as the directory leaves it out (ADR 0041).
                var exists = await database.Users.AnyAsync(user => user.Id == request.Id && !user.IsServiceAccount, cancellationToken).ConfigureAwait(false);
                return exists ? (request.Id, null, null) : (null, null, NotFound("This account does not exist."));
            case "group":
                // Only groups the caller belongs to, the same ones the directory shows them.
                var member = await database.GroupMembers.AnyAsync(entry => entry.GroupId == request.Id && entry.UserId == callerId, cancellationToken).ConfigureAwait(false);
                return member ? (null, request.Id, null) : (null, null, NotFound("This group does not exist."));
            default:
                return (null, null, Invalid("The kind must be user or group."));
        }
    }

    private static IResult Invalid(string title) => TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: title);

    private static IResult NotFound(string title) => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: title);
}
