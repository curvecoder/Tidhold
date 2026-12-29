using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>Turns the path of a file request into a grant, or into the answer that explains why it cannot be used.</summary>
internal sealed class FileRequestResolver(UserManager<TidholdUser> users, FileAccessPolicy policy, FileNameRules rules, HomeWriteLeases leases, FileLockStore locks, FolderProtection protection)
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
    /// Resolves a folder to list. The top of a share of one file resolves too: the caller must then show
    /// <see cref="FileAccessGrant.OnlyEntry"/> alone (ADR 0066).
    /// </summary>
    public Task<(FileAccessGrant? Grant, RelativePath Path, IResult? Failure)> ResolveListedAsync(HttpContext context, string? path) =>
        ResolveAsync(context, path, SpaceAccess.Read, FileLockScope.Entry, SpaceRoot.SingleEntry);

    /// <summary>
    /// Resolves <paramref name="path"/> in the space the request names (its <c>share</c> query parameter, or the user's home)
    /// for a request that needs <paramref name="required"/>.
    /// </summary>
    public Task<(FileAccessGrant? Grant, RelativePath Path, IResult? Failure)> ResolveAsync(HttpContext context, string? path, SpaceAccess required) =>
        ResolveAsync(context, path, required, FileLockScope.Entry);

    /// <summary>
    /// Resolves <paramref name="path"/> as <see cref="ResolveAsync(HttpContext, string?, SpaceAccess)"/> does. A change that
    /// writes (<see cref="SpaceAccess.Write"/>) is refused with 423 while a WebDAV lock of the <paramref name="scope"/> forbids it.
    /// Sharing or linking needs a higher right but writes nothing, so locks do not forbid it.
    /// </summary>
    public Task<(FileAccessGrant? Grant, RelativePath Path, IResult? Failure)> ResolveAsync(HttpContext context, string? path, SpaceAccess required, FileLockScope scope) =>
        ResolveAsync(context, path, required, scope, SpaceRoot.WholeFolder);

    private async Task<(FileAccessGrant? Grant, RelativePath Path, IResult? Failure)> ResolveAsync(
        HttpContext context, string? path, SpaceAccess required, FileLockScope scope, SpaceRoot root)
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

        var decision = await policy.AuthorizeAsync(userId, space, relative, required, root, context.RequestAborted).ConfigureAwait(false);
        if (decision.Grant is { } granted && required == SpaceAccess.Write
            && locks.Blocking(userId, granted.OwnerId, granted.HomePathOf(relative), FileLockStore.SubmittedTokens(context.Request), scope) is not null)
        {
            return (null, relative, TypedResults.Problem(
                "A WebDAV client, such as a mapped drive, has locked this file or folder. It can be changed once the client releases the lock or the lock expires.",
                statusCode: StatusCodes.Status423Locked,
                title: "This file is locked."));
        }

        var held = HoldWriteLease(context, decision, required);
        return held.Grant is { } grant ? (grant, relative, null) : (null, relative, AnswerTo(held.Refusal));
    }

    /// <summary>
    /// Whether what a share gave when a request began still holds, for a long upload or a wait: the answer that refuses it when
    /// the right was taken back, or when the share now leads to another path. None for the user's own home.
    /// </summary>
    public async Task<IResult?> RefuseIfTakenBackAsync(HttpContext context, FileAccessGrant grant, RelativePath path)
    {
        if (ShareIdOf(context) is not { } shareId)
        {
            return null;
        }

        // Asked as a read: the request holds its lease already, and a move of the home that starts meanwhile waits for it.
        var decision = await policy.AuthorizeAsync(grant.UserId, FileSpace.Share(shareId), path, SpaceAccess.Read, context.RequestAborted).ConfigureAwait(false);
        if (decision.Grant is not { } now)
        {
            return AnswerTo(decision.Refusal);
        }

        if (now.Access < SpaceAccess.Write)
        {
            return AnswerTo(FileAccessRefusal.AccessTooLow);
        }

        return string.Equals(now.FullPath, grant.FullPath, StringComparison.Ordinal) ? null : AnswerTo(FileAccessRefusal.SpaceNotFound);
    }

    /// <summary>
    /// The answer that refuses to replace, rename, move or delete an entry that exists, when its folder is protected (ADR 0076).
    /// Ask it once the home is held: the folder may have been protected while the request waited.
    /// </summary>
    public Task<IResult?> RefuseIfProtectedAsync(HttpContext context, FileAccessGrant grant, RelativePath path) =>
        protection.RefuseChangeAsync(context, grant, grant.HomePathOf(path));

    private static ProblemHttpResult AnswerTo(FileAccessRefusal? refusal) => refusal switch
    {
        FileAccessRefusal.SpaceNotFound => TypedResults.Problem(
            "The share does not exist, is no longer shared with you, or what it shared was removed.",
            statusCode: StatusCodes.Status404NotFound,
            title: "This share cannot be opened."),
        FileAccessRefusal.EntryNotFound => TypedResults.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "This file or folder does not exist."),
        FileAccessRefusal.AccessTooLow => TypedResults.Problem(
            "Your right on this share does not allow this change.",
            statusCode: StatusCodes.Status403Forbidden,
            title: "This change is not allowed."),
        FileAccessRefusal.HomeBeingMoved => TypedResults.Problem(
            "The administrator is moving these files to another disk: they can be opened, but not changed until the move ends.",
            statusCode: StatusCodes.Status423Locked,
            title: "These files are read-only for now."),
        FileAccessRefusal.LinkInPath => TypedResults.Problem(
            "A folder of this path is a link created outside Tidhold. Ask the administrator to remove it.",
            statusCode: StatusCodes.Status403Forbidden,
            title: "This path cannot be used."),
        _ => TypedResults.Problem(
            "The disk that holds your files cannot be reached. The administrator has been told by the health checks.",
            statusCode: StatusCodes.Status503ServiceUnavailable,
            title: "Your files are unavailable."),
    };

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
