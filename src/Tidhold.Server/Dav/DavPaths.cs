using Tidhold.Server.Files;

namespace Tidhold.Server.Dav;

/// <summary>Links in WebDAV answers and the paths clients name in their headers.</summary>
internal static class DavPaths
{
    /// <summary>The user's home.</summary>
    public const string Root = "/dav";

    /// <summary>The folders shared with the user, one below the other (ADR 0029).</summary>
    public const string SharesRoot = "/dav-shares";

    /// <summary>What synchronisation clients read (ADR 0059). They write through <see cref="Root"/>.</summary>
    public const string SyncRoot = "/dav-sync";

    private const string PlaceItem = "Tidhold.DavPlace";

    /// <summary>Whether the request is one of WebDAV's, which signs in with an app password only.</summary>
    public static bool IsDav(PathString path) =>
        path.StartsWithSegments(Root, StringComparison.OrdinalIgnoreCase) || path.StartsWithSegments(SharesRoot, StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments(SyncRoot, StringComparison.OrdinalIgnoreCase);

    /// <summary>Makes the links of the request and its <c>Destination</c> header relative to the share named <paramref name="name"/>.</summary>
    public static void UseShare(HttpContext context, string name) =>
        context.Items[PlaceItem] = new Place($"{context.Request.PathBase}{SharesRoot}/{Uri.EscapeDataString(name)}", [SharesRoot.TrimStart('/'), name]);

    /// <summary>The link of the list of shares.</summary>
    public static string SharesRootHref(HttpContext context) => $"{context.Request.PathBase}{SharesRoot}/";

    /// <summary>The link of a share in the list of shares.</summary>
    public static string ShareHref(HttpContext context, string name) => $"{context.Request.PathBase}{SharesRoot}/{Uri.EscapeDataString(name)}/";

    /// <summary>The escaped link of an entry, ending with <c>/</c> for a folder as clients expect.</summary>
    public static string Href(HttpContext context, RelativePath path, bool isFolder)
    {
        var escaped = string.Join('/', path.Segments.Select(Uri.EscapeDataString));
        var href = $"{PlaceOf(context).Prefix}/{escaped}";
        return isFolder && !path.IsRoot ? href + "/" : href;
    }

    /// <summary>
    /// The path the <c>Destination</c> header names in the place of the request (the home, or the same share), or null when
    /// it is missing or elsewhere. Its host is not compared: behind a proxy the client and the server can name this server
    /// differently, and the request already proved who sends it.
    /// </summary>
    public static string? DestinationOf(HttpContext context)
    {
        if (DestinationSegments(context) is not { } segments)
        {
            return null;
        }

        var place = PlaceOf(context).Parts;
        if (segments.Count < place.Count || !place.Select((segment, index) => SegmentMatches(segment, segments[index], index)).All(match => match))
        {
            return null;
        }

        return string.Join('/', segments.Skip(place.Count));
    }

    /// <summary>Whether the <c>Destination</c> header names another WebDAV place of this server, such as a share from the home.</summary>
    public static bool DestinationIsAnotherPlace(HttpContext context) =>
        DestinationSegments(context) is [var first, ..] && (Is(first, Root) || Is(first, SharesRoot)) && DestinationOf(context) is null;

    /// <summary>The <c>Overwrite</c> header: only <c>F</c> forbids replacing the destination (RFC 4918 10.6).</summary>
    public static bool MayOverwrite(HttpContext context) =>
        !string.Equals(context.Request.Headers["Overwrite"].ToString(), "F", StringComparison.OrdinalIgnoreCase);

    private static Place PlaceOf(HttpContext context) =>
        context.Items[PlaceItem] as Place ?? new Place($"{context.Request.PathBase}{Root}", [Root.TrimStart('/')]);

    // Segments are compared unescaped: a client may escape a share's name otherwise than the server's links do.
    private static List<string>? DestinationSegments(HttpContext context)
    {
        var value = context.Request.Headers["Destination"].ToString();
        if (value.Length == 0 || !Uri.TryCreate(value, UriKind.RelativeOrAbsolute, out var uri))
        {
            return null;
        }

        var path = uri.IsAbsoluteUri ? uri.AbsolutePath : value.Split('?', 2)[0];
        var pathBase = context.Request.PathBase.Value ?? string.Empty;
        if (pathBase.Length > 0)
        {
            if (!path.StartsWith(pathBase + "/", StringComparison.Ordinal))
            {
                return null;
            }

            path = path[pathBase.Length..];
        }

        return [.. path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString)];
    }

    // The fixed first segment is matched as routing matches it. A share's name exactly.
    private static bool SegmentMatches(string expected, string actual, int index) =>
        string.Equals(expected, actual, index == 0 ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static bool Is(string segment, string root) => string.Equals(segment, root.TrimStart('/'), StringComparison.OrdinalIgnoreCase);

    private sealed record Place(string Prefix, IReadOnlyList<string> Parts);
}
