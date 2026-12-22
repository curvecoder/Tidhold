using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Calendars;

/// <summary>
/// Sharing a calendar or an address book with an account or a group, read only or read and write (ADR 0045). Only the owner
/// gives and takes back rights: there is no manage right on a collection.
/// </summary>
internal static class PimGrantEndpoints
{
    public static async Task<IResult> GrantAsync(
        HttpContext context, Guid id, GrantRequest request, UserManager<TidholdUser> users, TidholdDbContext database, TimeProvider clock)
    {
        var cancellationToken = context.RequestAborted;
        if (ShareEndpoints.CallerOf(context, users) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        if (!await OwnsAsync(database, userId, id, cancellationToken).ConfigureAwait(false))
        {
            return TypedResults.NotFound();
        }

        if (ShareRightText.Parse(request.Right) is not { } right || right > ShareRight.Write)
        {
            return Invalid("The right must be read or write.");
        }

        var (granteeUser, granteeGroup, problem) = await FindGranteeAsync(request, userId, database, cancellationToken).ConfigureAwait(false);
        if (problem is not null)
        {
            return problem;
        }

        var grant = await database.PimGrants
            .FirstOrDefaultAsync(entry => entry.CollectionId == id && entry.UserId == granteeUser && entry.GroupId == granteeGroup, cancellationToken)
            .ConfigureAwait(false);
        if (grant is null)
        {
            database.PimGrants.Add(new PimGrant { Id = Guid.NewGuid(), CollectionId = id, UserId = granteeUser, GroupId = granteeGroup, Right = right, CreatedAt = clock.GetUtcNow() });
        }
        else
        {
            grant.Right = right;
        }

        try
        {
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return TypedResults.NoContent();
        }
        catch (DbUpdateException exception) when (ConstraintViolation.IsUniqueViolation(exception))
        {
            // The owner deleted the collection meanwhile, or gave the same right from another window at the same moment.
            return TypedResults.Problem("Someone changed this share at the same moment. Reload it and try again.", statusCode: StatusCodes.Status409Conflict, title: "The share changed meanwhile.");
        }
    }

    public static async Task<IResult> RevokeAsync(HttpContext context, Guid id, string kind, Guid granteeId, UserManager<TidholdUser> users, TidholdDbContext database)
    {
        var cancellationToken = context.RequestAborted;
        if (ShareEndpoints.CallerOf(context, users) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        if (!await OwnsAsync(database, userId, id, cancellationToken).ConfigureAwait(false))
        {
            return TypedResults.NotFound();
        }

        var grants = database.PimGrants.Where(entry => entry.CollectionId == id);
        var removed = kind switch
        {
            "user" => await grants.Where(entry => entry.UserId == granteeId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false),
            "group" => await grants.Where(entry => entry.GroupId == granteeId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false),
            _ => 0,
        };
        return removed > 0 ? TypedResults.NoContent() : NotFound("No such right on this calendar or address book.");
    }

    /// <summary>The rights given on each of the collections, with the names of whom they were given to.</summary>
    public static async Task<Dictionary<Guid, List<GrantSummary>>> SummariesAsync(TidholdDbContext database, IReadOnlyCollection<Guid> collectionIds, CancellationToken cancellationToken)
    {
        var toUsers = await database.PimGrants.AsNoTracking()
            .Where(grant => collectionIds.Contains(grant.CollectionId) && grant.UserId != null)
            .Join(database.Users, grant => grant.UserId, user => user.Id, (grant, user) => new { grant.CollectionId, Summary = new GrantSummary("user", user.Id, user.DisplayName, ShareRightText.Of(grant.Right)) })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var toGroups = await database.PimGrants.AsNoTracking()
            .Where(grant => collectionIds.Contains(grant.CollectionId) && grant.GroupId != null)
            .Join(database.Groups, grant => grant.GroupId, group => group.Id, (grant, group) => new { grant.CollectionId, Summary = new GrantSummary("group", group.Id, group.Name, ShareRightText.Of(grant.Right)) })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return toUsers.Concat(toGroups)
            .GroupBy(entry => entry.CollectionId)
            .ToDictionary(entries => entries.Key, entries => entries.Select(entry => entry.Summary).OrderBy(summary => summary.Name, StringComparer.CurrentCultureIgnoreCase).ToList());
    }

    private static Task<bool> OwnsAsync(TidholdDbContext database, Guid userId, Guid id, CancellationToken cancellationToken) =>
        database.PimCollections.AnyAsync(collection => collection.Id == id && collection.OwnerId == userId && collection.DeletedAt == null, cancellationToken);

    // The same checks as a share's grantee (ADR 0009): an existing account other than the owner, or a group the owner belongs to.
    private static async Task<(Guid? UserId, Guid? GroupId, IResult? Problem)> FindGranteeAsync(GrantRequest request, Guid ownerId, TidholdDbContext database, CancellationToken cancellationToken)
    {
        switch (request.Kind)
        {
            case "user" when request.Id == ownerId:
                return (null, null, Invalid("You hold every right on your own calendars and address books already."));
            case "user":
                // A disabled account is answered like an active one, so that this route cannot tell which accounts are disabled.
                // A service account has no calendars and is answered as unknown, as the directory leaves it out (ADR 0041).
                var exists = await database.Users.AnyAsync(user => user.Id == request.Id && !user.IsServiceAccount, cancellationToken).ConfigureAwait(false);
                return exists ? (request.Id, null, null) : (null, null, NotFound("This account does not exist."));
            case "group":
                var member = await database.GroupMembers.AnyAsync(entry => entry.GroupId == request.Id && entry.UserId == ownerId, cancellationToken).ConfigureAwait(false);
                return member ? (null, request.Id, null) : (null, null, NotFound("This group does not exist."));
            default:
                return (null, null, Invalid("The kind must be user or group."));
        }
    }

    private static IResult Invalid(string title) => TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: title);

    private static IResult NotFound(string title) => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: title);
}
