using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Dav;

/// <summary>A folder or a file shared with the user, under the name WebDAV shows it.</summary>
internal sealed record DavShareName(Guid ShareId, string Name);

/// <summary>
/// What is shared with the user under <c>/dav-shares/</c>: the root lists it, and each share is served by the same
/// handlers as the home, in its own space and with its rights (ADR 0029). A file shared on its own shows as a folder that
/// holds it, since a drive cannot be mapped to a file (ADR 0066).
/// </summary>
internal static class DavShareEndpoints
{
    private const string InfiniteDepth = "infinity";

    /// <summary>
    /// Names each share "folder (owner)". A mapped drive keeps the name, so a name must never come to open another share: the
    /// shares of an owner whose display name another account also has always carry the start of their id, and so do two shares
    /// that would get the same name. A slash, which a display name may hold, would split the name in two segments of the address.
    /// </summary>
    /// <param name="shares">The folders shared with the user.</param>
    /// <param name="sharedOwnerNames">Display names that more than one account has.</param>
    public static IReadOnlyList<DavShareName> NamesOf(IReadOnlyList<IncomingShare> shares, IReadOnlySet<string> sharedOwnerNames) =>
        [.. shares.GroupBy(share => $"{share.Name} ({share.OwnerName.Replace('/', '-').Replace('\\', '-')})", StringComparer.OrdinalIgnoreCase)
            .SelectMany(group => group.Select(share => group.Count() == 1 && !sharedOwnerNames.Contains(share.OwnerName)
                ? new DavShareName(share.Id, group.Key)
                : new DavShareName(share.Id, $"{group.Key} [{share.Id.ToString("N")[..8]}]")))
            .OrderBy(share => share.Name, StringComparer.OrdinalIgnoreCase)];

    /// <summary>The names under which the folders shared with the user appear.</summary>
    public static async Task<IReadOnlyList<DavShareName>> NamesForAsync(Guid userId, UserManager<TidholdUser> users, ShareCatalog catalog, CancellationToken cancellationToken)
    {
        var incoming = await catalog.IncomingAsync(userId, cancellationToken).ConfigureAwait(false);
        var displayNames = await users.Users.Select(user => user.DisplayName).ToListAsync(cancellationToken).ConfigureAwait(false);
        var shared = displayNames.GroupBy(name => name, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1).Select(group => group.Key);
        return NamesOf(incoming, new HashSet<string>(shared, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>Opens the share the route names for the handlers that follow, or answers 404 when the user has no such share.</summary>
    public static async ValueTask<object?> OpenShareAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var context = invocation.HttpContext;
        var users = context.RequestServices.GetRequiredService<UserManager<TidholdUser>>();
        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var name = context.GetRouteValue("share") as string ?? string.Empty;
        var catalog = context.RequestServices.GetRequiredService<ShareCatalog>();
        var names = await NamesForAsync(userId, users, catalog, context.RequestAborted).ConfigureAwait(false);

        // Its id too, for a client that must follow a share whatever its owner renames (ADR 0067). A name ends with the owner in
        // brackets, so an id is never the name of another share.
        var found = names.FirstOrDefault(share => string.Equals(share.Name, name, StringComparison.Ordinal))
            ?? (Guid.TryParseExact(name, "D", out var id) ? names.FirstOrDefault(share => share.ShareId == id) : null);
        if (found is null)
        {
            return TypedResults.NotFound();
        }

        FileRequestResolver.UseSpace(context, FileSpace.Share(found.ShareId));
        DavPaths.UseShare(context, name);
        return await next(invocation).ConfigureAwait(false);
    }

    /// <summary>PROPFIND of <c>/dav-shares/</c>: the root, and with depth 1 the folders shared with the user that can be opened.</summary>
    public static async Task<IResult> ListAsync(
        HttpContext context, UserManager<TidholdUser> users, ShareCatalog catalog, FileAccessPolicy policy, FileNameRules rules, TimeProvider clock)
    {
        var depth = context.Request.Headers["Depth"].ToString();
        if (string.Equals(depth, InfiniteDepth, StringComparison.OrdinalIgnoreCase))
        {
            return DavXml.Refused("propfind-finite-depth");
        }

        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var root = new DavResource(DavPaths.SharesRootHref(context), string.Empty, IsCollection: true, Length: null, clock.GetUtcNow());
        if (string.Equals(depth, "0", StringComparison.Ordinal))
        {
            return DavXml.Properties([root]);
        }

        var resources = new List<DavResource> { root };
        foreach (var share in await NamesForAsync(userId, users, catalog, context.RequestAborted).ConfigureAwait(false))
        {
            // A share whose folder or disk is gone is left out rather than listed as a folder that cannot be opened.
            var decision = await policy.AuthorizeAsync(userId, FileSpace.Share(share.ShareId), RelativePath.Root, SpaceAccess.Read, SpaceRoot.SingleEntry, context.RequestAborted).ConfigureAwait(false);
            if (decision.Grant is { } grant && ShownAs(grant, rules) is { } entry)
            {
                resources.Add(new DavResource(DavPaths.ShareHref(context, share.Name), share.Name, IsCollection: true, Length: null, entry.ModifiedAt));
            }
        }

        return DavXml.Properties(resources);
    }

    private static FileEntry? ShownAs(FileAccessGrant grant, FileNameRules rules)
    {
        if (grant.OnlyEntry is not null)
        {
            return FolderEntryReader.Read(grant, RelativePath.Root, rules, maximum: 1).Entries.FirstOrDefault();
        }

        return new DirectoryInfo(grant.FullPath) is { Exists: true } folder ? FileEntry.Of(folder) : null;
    }
}
