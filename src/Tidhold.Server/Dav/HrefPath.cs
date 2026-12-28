namespace Tidhold.Server.Dav;

/// <summary>The path of an address a WebDAV or CalDAV client sends, in a <c>Destination</c> header or a report.</summary>
internal static class HrefPath
{
    /// <summary>
    /// The path as it was written, still escaped and without its query, or null when the text is no address.
    /// A path alone is not given to <see cref="Uri"/>: on Linux it is a valid file path, whose <c>%</c> signs are escaped once
    /// more, so that <c>a%40b.ics</c> no longer names <c>a@b.ics</c>.
    /// </summary>
    public static string? Of(string href)
    {
        var value = href.Trim();
        if (value.StartsWith('/'))
        {
            return value.IndexOfAny(['?', '#']) is var end and >= 0 ? value[..end] : value;
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri.AbsolutePath : null;
    }
}
