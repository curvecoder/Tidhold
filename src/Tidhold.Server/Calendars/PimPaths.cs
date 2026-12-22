using System.Globalization;

namespace Tidhold.Server.Calendars;

/// <summary>Which of the three roots of calendars and contacts a request names.</summary>
internal enum PimRoot
{
    Principal,
    Calendars,
    Contacts,
}

/// <summary>
/// What a request names below a root: the root itself, a collection, or an object of a collection. <see cref="ObjectName"/>
/// is the name as the client sent it, unchecked: the handlers that store it check it with <see cref="PimPaths.IsValidName"/>.
/// </summary>
internal sealed record PimTarget(PimRoot Root, Guid? CollectionId, string? ObjectName)
{
    public PimKind? Kind => Root switch
    {
        PimRoot.Calendars => PimKind.Calendar,
        PimRoot.Contacts => PimKind.AddressBook,
        _ => null,
    };
}

/// <summary>The addresses of calendars and address books, and the reading of the ones clients send (ADR 0045).</summary>
internal static class PimPaths
{
    /// <summary>The principal of the signed-in account: the same address for every account, so that none tells a user name.</summary>
    public const string PrincipalRoot = "/dav-principal";

    /// <summary>The calendar home of the signed-in account.</summary>
    public const string CalendarsRoot = "/dav-calendars";

    /// <summary>The address book home of the signed-in account.</summary>
    public const string ContactsRoot = "/dav-contacts";

    /// <summary>The roots, in the order of <see cref="PimRoot"/>.</summary>
    public static readonly IReadOnlyList<string> Roots = [PrincipalRoot, CalendarsRoot, ContactsRoot];

    /// <summary>Whether the request is one of calendars and contacts, which signs in with an app password only.</summary>
    public static bool IsPim(PathString path) => Roots.Any(root => path.StartsWithSegments(root, StringComparison.OrdinalIgnoreCase));

    public static string PrincipalHref(HttpContext context) => $"{context.Request.PathBase}{PrincipalRoot}/";

    public static string HomeHref(HttpContext context, PimKind kind) => $"{context.Request.PathBase}{RootOf(kind)}/";

    public static string CollectionHref(HttpContext context, PimKind kind, Guid id) =>
        $"{HomeHref(context, kind)}{id.ToString("N", CultureInfo.InvariantCulture)}/";

    public static string ObjectHref(HttpContext context, PimKind kind, Guid id, string name) => CollectionHref(context, kind, id) + Uri.EscapeDataString(name);

    public static string RootOf(PimKind kind) => kind == PimKind.Calendar ? CalendarsRoot : ContactsRoot;

    /// <summary>What the path of the request names, or null when it names nothing that can exist.</summary>
    public static PimTarget? TargetOf(HttpContext context)
    {
        var path = context.Request.Path;
        for (var index = 0; index < Roots.Count; index++)
        {
            if (path.StartsWithSegments(Roots[index], StringComparison.OrdinalIgnoreCase, out var rest))
            {
                // The server decodes the path once and leaves an escaped slash as it came, which no name may hold.
                return Read((PimRoot)index, rest.Value ?? string.Empty, unescape: false);
            }
        }

        return null;
    }

    /// <summary>
    /// What a <c>href</c> of a report names, absolute or not, or null when it is not an address of this server's calendars and
    /// contacts. Its host is not compared, for the same reason as the <c>Destination</c> of WebDAV: behind a proxy the client
    /// names the server otherwise.
    /// </summary>
    public static PimTarget? TargetOf(HttpContext context, string href)
    {
        if (!Uri.TryCreate(href.Trim(), UriKind.RelativeOrAbsolute, out var uri))
        {
            return null;
        }

        var path = uri.IsAbsoluteUri ? uri.AbsolutePath : uri.OriginalString.Split('?', 2)[0];
        var pathBase = context.Request.PathBase.Value ?? string.Empty;
        if (pathBase.Length > 0)
        {
            if (!path.StartsWith(pathBase + "/", StringComparison.Ordinal))
            {
                return null;
            }

            path = path[pathBase.Length..];
        }

        if (!path.StartsWith('/'))
        {
            return null;
        }

        for (var index = 0; index < Roots.Count; index++)
        {
            if (new PathString(path).StartsWithSegments(Roots[index], StringComparison.OrdinalIgnoreCase, out var rest))
            {
                return Read((PimRoot)index, rest.Value ?? string.Empty, unescape: true);
            }
        }

        return null;
    }

    /// <summary>
    /// Whether a client may give an object this name: not empty, not <c>.</c> or <c>..</c>, no slash, backslash or control
    /// character, and no longer than the database holds.
    /// </summary>
    public static bool IsValidName(string name) =>
        name.Length is > 0 and <= PimConfiguration.StoredObjectNameMaximumLength
        && name is not "." and not ".."
        && !name.Any(character => character is '/' or '\\' || char.IsControl(character));

    private static PimTarget? Read(PimRoot root, string rest, bool unescape)
    {
        var segments = rest.Split('/');
        var count = segments.Length;
        while (count > 0 && segments[count - 1].Length == 0)
        {
            count--;
        }

        var first = count > 0 && segments[0].Length == 0 ? 1 : 0;
        var parts = segments[first..count];
        if (parts.Length == 0)
        {
            return new PimTarget(root, null, null);
        }

        if (root == PimRoot.Principal || parts.Length > 2 || !Guid.TryParseExact(parts[0], "N", out var id))
        {
            return null;
        }

        if (parts.Length == 1)
        {
            return new PimTarget(root, id, null);
        }

        var name = unescape ? Uri.UnescapeDataString(parts[1]) : parts[1];
        return !unescape && name.Contains("%2F", StringComparison.OrdinalIgnoreCase) ? new PimTarget(root, id, "/") : new PimTarget(root, id, name);
    }
}
