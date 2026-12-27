using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Groups;

/// <summary>Groups as an administrator manages them: list with members, create, rename, delete, add and remove members.</summary>
internal static class GroupAdministrationEndpoints
{
    public static RouteGroupBuilder MapGroupAdministrationEndpoints(this RouteGroupBuilder administration)
    {
        var groups = administration.MapGroup("/groups");
        groups.MapGet(string.Empty, ListAsync);
        groups.MapPost(string.Empty, CreateAsync);
        groups.MapPost("/{id:guid}/rename", RenameAsync);
        groups.MapDelete("/{id:guid}", DeleteAsync);
        groups.MapPut("/{id:guid}/members/{userId:guid}", AddMemberAsync);
        groups.MapDelete("/{id:guid}/members/{userId:guid}", RemoveMemberAsync);

        return administration;
    }

    private static async Task<IResult> ListAsync(HttpContext context, TidholdDbContext database)
    {
        var groups = await database.Groups.AsNoTracking()
            .OrderBy(group => group.NormalizedName)
            .Select(group => new GroupSummary(
                group.Id,
                group.Name,
                database.GroupMembers
                    .Where(member => member.GroupId == group.Id)
                    .Join(database.Users, member => member.UserId, user => user.Id, (_, user) => user)
                    .OrderBy(user => user.UserName)
                    .Select(user => new GroupMemberSummary(user.Id, user.UserName ?? string.Empty, user.DisplayName))
                    .ToList()))
            .ToListAsync(context.RequestAborted)
            .ConfigureAwait(false);

        return TypedResults.Ok(groups);
    }

    private static async Task<IResult> CreateAsync(
        HttpContext context,
        GroupNameRequest request,
        TidholdDbContext database,
        TimeProvider timeProvider,
        IOptions<GroupOptions> options)
    {
        var (name, error) = GroupName.Create(request.Name, options.Value.NameMaximumLength);
        if (name is null)
        {
            return InvalidName(error);
        }

        if (await NameTakenAsync(database, name, exceptId: null, context.RequestAborted).ConfigureAwait(false))
        {
            return NameTaken();
        }

        var group = new UserGroup { Id = Guid.NewGuid(), Name = name.Value, NormalizedName = name.Normalized, CreatedAt = timeProvider.GetUtcNow() };
        database.Groups.Add(group);
        if (!await TrySaveAsync(database, context.RequestAborted).ConfigureAwait(false))
        {
            return NameTaken();
        }

        return TypedResults.Created($"/api/admin/groups/{group.Id}", new GroupSummary(group.Id, group.Name, []));
    }

    private static async Task<IResult> RenameAsync(HttpContext context, Guid id, GroupNameRequest request, TidholdDbContext database, IOptions<GroupOptions> options)
    {
        var (name, error) = GroupName.Create(request.Name, options.Value.NameMaximumLength);
        if (name is null)
        {
            return InvalidName(error);
        }

        if (await database.Groups.FindAsync([id], context.RequestAborted).ConfigureAwait(false) is not { } group)
        {
            return TypedResults.NotFound();
        }

        if (await NameTakenAsync(database, name, id, context.RequestAborted).ConfigureAwait(false))
        {
            return NameTaken();
        }

        group.Name = name.Value;
        group.NormalizedName = name.Normalized;
        return await TrySaveAsync(database, context.RequestAborted).ConfigureAwait(false) ? TypedResults.NoContent() : NameTaken();
    }

    private static async Task<IResult> DeleteAsync(HttpContext context, Guid id, TidholdDbContext database, FileLockStore locks)
    {
        var members = await database.GroupMembers.Where(member => member.GroupId == id).Select(member => member.UserId).ToListAsync(context.RequestAborted).ConfigureAwait(false);
        if (await database.Groups.Where(group => group.Id == id).ExecuteDeleteAsync(context.RequestAborted).ConfigureAwait(false) == 0)
        {
            return TypedResults.NotFound();
        }

        members.ForEach(locks.ForgetInSharesOfOthers);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> AddMemberAsync(HttpContext context, Guid id, Guid userId, TidholdDbContext database)
    {
        var groupExists = await database.Groups.AnyAsync(group => group.Id == id, context.RequestAborted).ConfigureAwait(false);
        var user = await database.Users.AsNoTracking().Where(candidate => candidate.Id == userId).Select(candidate => new { candidate.IsServiceAccount }).FirstOrDefaultAsync(context.RequestAborted).ConfigureAwait(false);
        if (!groupExists || user is null)
        {
            return TypedResults.NotFound();
        }

        // A group opens shares and the directory of its members. A service account has no files and must not be offered
        // the shares of a group (ADR 0041).
        if (user.IsServiceAccount)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: "A service account cannot be a member of a group.");
        }

        // Adding a member twice changes nothing, so a repeated request from the interface is harmless.
        if (!await database.GroupMembers.AnyAsync(member => member.GroupId == id && member.UserId == userId, context.RequestAborted).ConfigureAwait(false))
        {
            database.GroupMembers.Add(new UserGroupMember { GroupId = id, UserId = userId });

            // A concurrent request that added the same member first leaves the result this one asked for.
            await TrySaveAsync(database, context.RequestAborted).ConfigureAwait(false);

            // The group or the account may have been deleted meanwhile, which refuses the write as well.
            if (!await database.GroupMembers.AnyAsync(member => member.GroupId == id && member.UserId == userId, context.RequestAborted).ConfigureAwait(false))
            {
                return TypedResults.NotFound();
            }
        }

        return TypedResults.NoContent();
    }

    private static async Task<IResult> RemoveMemberAsync(HttpContext context, Guid id, Guid userId, TidholdDbContext database, FileLockStore locks)
    {
        await database.GroupMembers.Where(member => member.GroupId == id && member.UserId == userId).ExecuteDeleteAsync(context.RequestAborted).ConfigureAwait(false);
        locks.ForgetInSharesOfOthers(userId);
        return TypedResults.NoContent();
    }

    // The checks before each write leave a window in which a concurrent request takes the name or adds the member. The
    // unique index then refuses the write, and the caller answers as if its own check had found the conflict.
    private static async Task<bool> TrySaveAsync(TidholdDbContext database, CancellationToken cancellationToken)
    {
        try
        {
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException exception) when (ConstraintViolation.IsUniqueViolation(exception))
        {
            return false;
        }
    }

    private static Task<bool> NameTakenAsync(TidholdDbContext database, GroupName name, Guid? exceptId, CancellationToken cancellationToken) =>
        database.Groups.AnyAsync(group => group.NormalizedName == name.Normalized && group.Id != exceptId, cancellationToken);

    private static IResult InvalidName(string? error) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["name"] = [error ?? string.Empty] });

    private static IResult NameTaken() =>
        TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: "Another group already has this name.");
}
