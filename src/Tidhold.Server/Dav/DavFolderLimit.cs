using Tidhold.Server.Files;

namespace Tidhold.Server.Dav;

/// <summary>
/// Keeps a request signed in with an app password limited to one folder inside that folder (ADR 0044): the folder becomes the
/// space of the request, resolved by the same policy as a share, and the folders shared with the user stay closed.
/// </summary>
internal static class DavFolderLimit
{
    /// <summary>Claim that carries the folder, as a path from the home, of a limited app password.</summary>
    public const string ClaimType = "tidhold:dav-folder";

    /// <summary>Claim present when the folder of a limited app password was deleted or replaced since it was made.</summary>
    public const string DetachedClaimType = "tidhold:dav-folder-detached";

    /// <summary>The folder the signed-in app password is limited to, or null when it opens the whole home.</summary>
    public static string? FolderOf(HttpContext context) => context.User.FindFirst(ClaimType)?.Value;

    /// <summary>
    /// Resolves the paths of a <c>/dav/</c> request below the folder of a limited app password, and answers 404 to every
    /// request of a password whose folder is gone.
    /// </summary>
    public static ValueTask<object?> OpenFolderAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        if (invocation.HttpContext.User.HasClaim(claim => string.Equals(claim.Type, DetachedClaimType, StringComparison.Ordinal)))
        {
            return ValueTask.FromResult<object?>(TypedResults.NotFound());
        }

        // Chosen for a whole home too: the shares have their own address, and a query naming one is not followed here.
        FileRequestResolver.UseSpace(invocation.HttpContext, FolderOf(invocation.HttpContext) is { } folder ? FileSpace.HomeFolder(folder) : FileSpace.Home);

        return next(invocation);
    }

    /// <summary>Answers 404 under <c>/dav-shares/</c> to a limited app password, as if the user had no share.</summary>
    public static async ValueTask<object?> RefuseSharesAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next) =>
        FolderOf(invocation.HttpContext) is null ? await next(invocation).ConfigureAwait(false) : TypedResults.NotFound();
}
