using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>Turns the path of a file request into a grant, or into the answer that explains why it cannot be used.</summary>
internal sealed class FileRequestResolver(UserManager<TidholdUser> users, FileAccessPolicy policy, FileNameRules rules)
{
    /// <summary>
    /// Resolves <paramref name="path"/> in the space the request names (its <c>share</c> query parameter, or the user's home)
    /// for a request that needs <paramref name="required"/>.
    /// </summary>
    public async Task<(FileAccessGrant? Grant, RelativePath Path, IResult? Failure)> ResolveAsync(HttpContext context, string? path, SpaceAccess required)
    {
        var shareText = context.Request.Query["share"].ToString();
        var space = FileSpace.Home;
        if (shareText.Length > 0)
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
        return decision switch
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
}
