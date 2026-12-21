using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>Turns the path of a file request into a grant, or into the answer that explains why it cannot be used.</summary>
internal sealed class FileRequestResolver(UserManager<TidholdUser> users, FileAccessPolicy policy, FileNameRules rules, HomeWriteLeases leases, FileLockStore locks)
{
    private const string SpaceItem = "Tidhold.FileSpace";

    /// <summary>Makes the requests of this HTTP request resolve in <paramref name="space"/>, as a WebDAV share route names it.</summary>
    public static void UseSpace(HttpContext context, FileSpace space) => context.Items[SpaceItem] = space;

    /// <summary>The share the request works in, named by a WebDAV share route or by its <c>share</c> query parameter, or none for a home.</summary>
    public static Guid? ShareIdOf(HttpContext context)
    {
        if (context.Items[SpaceItem] is FileSpace chosen)
        {
            return chosen.ShareId;
        }

        return Guid.TryParse(context.Request.Query["share"].ToString(), out var shareId) ? shareId : null;
    }

    /// <summary>
    /// Resolves <paramref name="path"/> in the space the request names (its <c>share</c> query parameter, or the user's home)
    /// for a request that needs <paramref name="required"/>.
    /// </summary>
    public Task<(FileAccessGrant? Grant, RelativePath Path, IResult? Failure)> ResolveAsync(HttpContext context, string? path, SpaceAccess required) =>
        ResolveAsync(context, path, required, FileLockScope.Entry);

    /// <summary>
    /// Resolves <paramref name="path"/> as <see cref="ResolveAsync(HttpContext, string?, SpaceAccess)"/> does; a change that
    /// writes (<see cref="SpaceAccess.Write"/>) is refused with 423 while a WebDAV lock of the <paramref name="scope"/> forbids it.
    /// Sharing or linking needs a higher right but writes nothing, so locks do not forbid it.
    /// </summary>
    public async Task<(FileAccessGrant? Grant, RelativePath Path, IResult? Failure)> ResolveAsync(HttpContext context, string? path, SpaceAccess required, FileLockScope scope)
    {
        var shareText = context.Request.Query["share"].ToString();
        var space = context.Items[SpaceItem] is FileSpace chosen ? chosen : FileSpace.Home;
        if (shareText.Length > 0 && context.Items[SpaceItem] is null)
        {
            if (!Guid.TryParse(shareText, out var shareId))
            {
                return (null, RelativePath.Root, TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The share id is not valid."));
            }

            space = FileSpace.Share(shareId);
        }

        var (relative, error) = RelativePath.Parse(path, rules);
        if (relative is null)
        {
            return (null, RelativePath.Root, TypedResults.Problem(error, statusCode: StatusCodes.Status400BadRequest, title: "The path is not valid."));
        }

        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return (null, relative, TypedResults.Unauthorized());
        }

        var decision = await policy.AuthorizeAsync(userId, space, relative, required, context.RequestAborted).ConfigureAwait(false);
        if (decision.Grant is { } granted && required == SpaceAccess.Write
            && locks.Blocking(userId, granted.OwnerId, granted.HomePathOf(relative), FileLockStore.SubmittedTokens(context.Request), scope) is not null)
        {
            return (null, relative, TypedResults.Problem(
                "A WebDAV client, such as a mapped drive, has locked this file or folder; it can be changed once the client releases the lock or the lock expires.",
                statusCode: StatusCodes.Status423Locked,
                title: "This file is locked."));
        }

        return HoldWriteLease(context, decision, required) switch
        {
            { Grant: { } grant } => (grant, relative, null),
            { Refusal: FileAccessRefusal.SpaceNotFound } => (null, relative, TypedResults.Problem(
                "The share does not exist, is no longer shared with you, or its folder was removed.",
                statusCode: StatusCodes.Status404NotFound,
                title: "This share cannot be opened.")),
            { Refusal: FileAccessRefusal.AccessTooLow } => (null, relative, TypedResults.Problem(
                "Your right on this share does not allow this change.",
                statusCode: StatusCodes.Status403Forbidden,
                title: "This change is not allowed.")),
            { Refusal: FileAccessRefusal.HomeBeingMoved } => (null, relative, TypedResults.Problem(
                "The administrator is moving these files to another disk: they can be opened, but not changed until the move ends.",
                statusCode: StatusCodes.Status423Locked,
                title: "These files are read-only for now.")),
            { Refusal: FileAccessRefusal.LinkInPath } => (null, relative, TypedResults.Problem(
                "A folder of this path is a link created outside Tidhold; ask the administrator to remove it.",
                statusCode: StatusCodes.Status403Forbidden,
                title: "This path cannot be used.")),
            _ => (null, relative, TypedResults.Problem(
                "The disk that holds your files cannot be reached; the administrator has been told by the health checks.",
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Your files are unavailable.")),
        };
    }

    // A write holds a lease until the response ends, so that a move of the home waits for it to finish (ADR 0013).
    private FileAccessDecision HoldWriteLease(HttpContext context, FileAccessDecision decision, SpaceAccess required)
    {
        if (decision.Grant is not { } grant || required < SpaceAccess.Write)
        {
            return decision;
        }

        if (leases.TryEnter(grant.OwnerId) is not { } lease)
        {
            return FileAccessDecision.Refuse(FileAccessRefusal.HomeBeingMoved);
        }

        context.Response.RegisterForDispose(lease);
        return decision;
    }
}
