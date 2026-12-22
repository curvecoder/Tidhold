using System.Xml;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Dav;

/// <summary>WebDAV requests that read: OPTIONS, PROPFIND, GET and HEAD, and the property and lock requests that change nothing.</summary>
internal static class DavReadEndpoints
{
    public const string AllowedMethods = "OPTIONS, PROPFIND, PROPPATCH, GET, HEAD, PUT, DELETE, MKCOL, MOVE, COPY, LOCK, UNLOCK";

    private const string InfiniteDepth = "infinity";

    public static IResult Options(HttpContext context)
    {
        context.Response.Headers["DAV"] = "1, 2";
        context.Response.Headers["MS-Author-Via"] = "DAV";
        context.Response.Headers.Allow = AllowedMethods;
        return TypedResults.Ok();
    }

    public static async Task<IResult> PropfindAsync(
        HttpContext context, string? path, FileRequestResolver resolver, FileNameRules rules, StorageQuotaService quotas, IFreeSpaceReader freeSpace, IOptions<DavOptions> options)
    {
        // A whole tree in one answer could hold every file of the account (RFC 4918 9.1).
        if (string.Equals(context.Request.Headers["Depth"].ToString(), InfiniteDepth, StringComparison.OrdinalIgnoreCase))
        {
            return DavXml.Refused("propfind-finite-depth");
        }

        var (grant, relative, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Read).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        if (File.Exists(grant.FullPath))
        {
            return DavXml.Properties([ResourceOf(context, relative, FileEntry.Of(new FileInfo(grant.FullPath)))]);
        }

        var folder = new DirectoryInfo(grant.FullPath);
        if (!folder.Exists)
        {
            return TypedResults.NotFound();
        }

        // The quota is the account's: a password limited to one folder must not learn how much the rest of the home holds (ADR 0044).
        var quota = DavFolderLimit.FolderOf(context) is null ? await QuotaOfAsync(grant, quotas, freeSpace, context.RequestAborted).ConfigureAwait(false) : null;
        var self = ResourceOf(context, relative, FileEntry.Of(folder)) with { Quota = quota };
        if (string.Equals(context.Request.Headers["Depth"].ToString(), "0", StringComparison.Ordinal))
        {
            return DavXml.Properties([self]);
        }

        var (entries, _) = FolderEntryReader.Read(folder, relative, rules, options.Value.MaximumListingEntries);
        var children = entries.Select(entry => relative.Append(entry.Name, rules).Path is { } child ? ResourceOf(context, child, entry) : null).OfType<DavResource>();
        return DavXml.Properties([self, .. children]);
    }

    public static async Task<IResult> GetAsync(HttpContext context, string? path, FileRequestResolver resolver)
    {
        var (grant, _, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Read).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        // A folder has no content to download over WebDAV. Its entries come from PROPFIND.
        return Directory.Exists(grant.FullPath)
            ? TypedResults.StatusCode(StatusCodes.Status405MethodNotAllowed)
            : await FileEndpoints.DownloadAsync(context, path, resolver).ConfigureAwait(false);
    }

    public static async Task<IResult> ProppatchAsync(HttpContext context, string? path, FileRequestResolver resolver)
    {
        var (grant, relative, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Write).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        var isFolder = Directory.Exists(grant.FullPath);
        if (!isFolder && !File.Exists(grant.FullPath))
        {
            return TypedResults.NotFound();
        }

        var names = await DavRequestBody.PropertyNamesAsync(context.Request.Body, context.RequestAborted).ConfigureAwait(false);
        return names is null
            ? TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The request body is not a WebDAV property update.")
            : DavXml.PropertiesSet(DavPaths.Href(context, relative, isFolder), names);
    }

    /// <summary>
    /// Hands out a lock token without locking anything: Finder and Office refuse to write to a server without locks, and
    /// two clients writing one file keep the last write, as in the interface (ADR 0027).
    /// </summary>
    /// <summary>
    /// Takes a lock, or renews the one whose token the request sends when it has no body (RFC 4918 9.10.2). The lifetime is
    /// the server's: a client asking for longer renews sooner.
    /// </summary>
    public static async Task<IResult> LockAsync(
        HttpContext context, string? path, FileRequestResolver resolver, FileLockStore locks, UserManager<TidholdUser> users, IOptions<DavOptions> options)
    {
        var (grant, relative, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Write).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var isFolder = Directory.Exists(grant.FullPath);
        var href = DavPaths.Href(context, relative, isFolder);
        var homePath = grant.HomePathOf(relative);
        var lifetime = options.Value.LockTimeout;
        var hasBody = context.Request.ContentLength > 0 || context.Request.Headers.TransferEncoding.Count > 0;
        if (!hasBody)
        {
            if (locks.Refresh(userId, grant.OwnerId, homePath, FileLockStore.SubmittedTokens(context.Request), lifetime) is not { } renewed)
            {
                return TypedResults.StatusCode(StatusCodes.Status412PreconditionFailed);
            }

            return DavXml.Lock(StatusCodes.Status200OK, href, renewed.Token, renewed.Infinite, lifetime);
        }

        // Depth defaults to infinity. On a file it changes nothing (RFC 4918 9.10.3).
        var infinite = isFolder && !string.Equals(context.Request.Headers["Depth"].ToString(), "0", StringComparison.Ordinal);
        var (taken, refusal) = locks.Take(userId, grant.OwnerId, homePath, infinite, lifetime, options.Value.MaximumLocksPerAccount);
        if (taken is null)
        {
            return refusal == FileLockRefusal.TooMany
                ? TypedResults.Problem(
                    $"This account holds {options.Value.MaximumLocksPerAccount} locks already. A client must release some first.",
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "Too many locks.")
                : TypedResults.StatusCode(StatusCodes.Status423Locked);
        }

        context.Response.Headers["Lock-Token"] = $"<{taken.Token}>";
        return DavXml.Lock(StatusCodes.Status200OK, href, taken.Token, taken.Infinite, lifetime);
    }

    /// <summary>Releases a lock of the account. Another account's lock stays, even when its token is known.</summary>
    public static async Task<IResult> UnlockAsync(HttpContext context, string? path, FileRequestResolver resolver, FileLockStore locks, UserManager<TidholdUser> users)
    {
        var (grant, relative, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Read).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var token = context.Request.Headers["Lock-Token"].ToString().Trim().TrimStart('<').TrimEnd('>');
        return locks.Release(userId, grant.OwnerId, grant.HomePathOf(relative), token) switch
        {
            FileUnlockResult.Released => TypedResults.NoContent(),
            FileUnlockResult.NotHolder => TypedResults.StatusCode(StatusCodes.Status403Forbidden),
            _ => TypedResults.StatusCode(StatusCodes.Status409Conflict),
        };
    }

    public static StatusCodeHttpResult NotAllowed(HttpContext context)
    {
        context.Response.Headers.Allow = AllowedMethods;
        return TypedResults.StatusCode(StatusCodes.Status405MethodNotAllowed);
    }

    private static DavResource ResourceOf(HttpContext context, RelativePath path, FileEntry entry) =>
        new(DavPaths.Href(context, path, entry.IsFolder), path.IsRoot ? string.Empty : entry.Name, entry.IsFolder, entry.Size, entry.ModifiedAt);

    private static async Task<DavQuota> QuotaOfAsync(FileAccessGrant grant, StorageQuotaService quotas, IFreeSpaceReader freeSpace, CancellationToken cancellationToken)
    {
        var used = await quotas.UsageOfAsync(grant.OwnerId, cancellationToken).ConfigureAwait(false);
        var disk = freeSpace.GetAvailableBytes(grant.LocationRootPath) ?? 0;
        var left = await quotas.LimitOfAsync(grant.OwnerId, cancellationToken).ConfigureAwait(false) is { } limit ? Math.Min(Math.Max(limit - used, 0), disk) : disk;
        return new DavQuota(used, left);
    }
}
