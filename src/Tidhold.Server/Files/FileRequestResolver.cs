using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>Turns the path of a file request into a grant, or into the answer that explains why it cannot be used.</summary>
internal sealed class FileRequestResolver(UserManager<TidholdUser> users, FileAccessPolicy policy, FileNameRules rules)
{
    public async Task<(FileAccessGrant? Grant, RelativePath Path, IResult? Failure)> ResolveAsync(HttpContext context, string? path)
    {
        var (relative, error) = RelativePath.Parse(path, rules);
        if (relative is null)
        {
            return (null, RelativePath.Root, TypedResults.Problem(error, statusCode: StatusCodes.Status400BadRequest, title: "The path is not valid."));
        }

        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return (null, relative, TypedResults.Unauthorized());
        }

        var decision = await policy.AuthorizeAsync(userId, FileSpace.Home, relative, context.RequestAborted).ConfigureAwait(false);
        return decision switch
        {
            { Grant: { } grant } => (grant, relative, null),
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
