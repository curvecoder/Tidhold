using System.Xml;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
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

        var quota = await QuotaOfAsync(grant, quotas, freeSpace, context.RequestAborted).ConfigureAwait(false);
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

        // A folder has no content to download over WebDAV; its entries come from PROPFIND.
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
    public static async Task<IResult> LockAsync(HttpContext context, string? path, FileRequestResolver resolver, IOptions<DavOptions> options)
    {
        var (grant, relative, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Write).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        var token = $"opaquelocktoken:{Guid.NewGuid()}";
        context.Response.Headers["Lock-Token"] = $"<{token}>";
        return DavXml.Lock(StatusCodes.Status200OK, DavPaths.Href(context, relative, Directory.Exists(grant.FullPath)), token, options.Value.LockTimeout);
    }

    public static NoContent Unlock() => TypedResults.NoContent();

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
