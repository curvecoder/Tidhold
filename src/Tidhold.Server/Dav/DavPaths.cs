using Tidhold.Server.Files;

namespace Tidhold.Server.Dav;

/// <summary>Links in WebDAV answers and the paths clients name in their headers.</summary>
internal static class DavPaths
{
    public const string Root = "/dav";

    /// <summary>The escaped link of an entry, ending with <c>/</c> for a folder as clients expect.</summary>
    public static string Href(HttpContext context, RelativePath path, bool isFolder)
    {
        var escaped = string.Join('/', path.Segments.Select(Uri.EscapeDataString));
        var href = $"{context.Request.PathBase}{Root}/{escaped}";
        return isFolder && !path.IsRoot ? href + "/" : href;
    }

    /// <summary>
    /// The path the <c>Destination</c> header names below <c>/dav/</c>, or null when it is missing or elsewhere. Its host is not
    /// compared: behind a proxy the client and the server can name this server differently, and the request already
    /// proved who sends it.
    /// </summary>
    public static string? DestinationOf(HttpContext context)
    {
        var value = context.Request.Headers["Destination"].ToString();
        if (value.Length == 0 || !Uri.TryCreate(value, UriKind.RelativeOrAbsolute, out var uri))
        {
            return null;
        }

        var path = uri.IsAbsoluteUri ? uri.AbsolutePath : value.Split('?', 2)[0];
        var prefix = $"{context.Request.PathBase}{Root}";
        if (!string.Equals(path, prefix, StringComparison.Ordinal) && !path.StartsWith(prefix + "/", StringComparison.Ordinal))
        {
            return null;
        }

        return string.Join('/', path[prefix.Length..].Trim('/').Split('/').Select(Uri.UnescapeDataString));
    }

    /// <summary>The <c>Overwrite</c> header: only <c>F</c> forbids replacing the destination (RFC 4918 10.6).</summary>
    public static bool MayOverwrite(HttpContext context) =>
        !string.Equals(context.Request.Headers["Overwrite"].ToString(), "F", StringComparison.OrdinalIgnoreCase);
}
