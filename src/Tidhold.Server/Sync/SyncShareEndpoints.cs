using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Sync;

/// <summary>Something shared with the account, that a client may keep a copy of.</summary>
/// <param name="Id">Names the share for as long as it exists, whatever its owner renames.</param>
/// <param name="Name">Name of the folder or of the file.</param>
/// <param name="Owner">Name of its owner.</param>
/// <param name="Right"><c>read</c>, <c>write</c> or <c>manage</c>.</param>
/// <param name="IsFile">Whether it is one file.</param>
internal sealed record SyncShare(Guid Id, string Name, string Owner, string Right, bool IsFile);

/// <summary>What others share with the account of a synchronisation client (ADR 0067).</summary>
internal static class SyncShareEndpoints
{
    private const string ShareParameter = "share";

    /// <summary>
    /// Route of a share. Its id is in the path: a server that does not know it answers 404, where it would ignore a query and
    /// answer with the account's own files.
    /// </summary>
    public const string Route = $"/shares/{{{ShareParameter}:guid}}";

    public static async Task<IResult> ListAsync(HttpContext context, UserManager<TidholdUser> users, ShareCatalog catalog)
    {
        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var shares = await catalog.IncomingAsync(userId, context.RequestAborted).ConfigureAwait(false);
        return TypedResults.Ok(shares.Select(share => new SyncShare(share.Id, share.Name, share.OwnerName, share.Right, share.IsFile)));
    }

    /// <summary>Resolves the paths of the request in the share its route names. The access point says whether it may be opened.</summary>
    public static ValueTask<object?> OpenAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var context = invocation.HttpContext;
        if (!Guid.TryParse(context.GetRouteValue(ShareParameter) as string, out var share))
        {
            return ValueTask.FromResult<object?>(TypedResults.NotFound());
        }

        FileRequestResolver.UseSpace(context, FileSpace.Share(share));
        return next(invocation);
    }
}
