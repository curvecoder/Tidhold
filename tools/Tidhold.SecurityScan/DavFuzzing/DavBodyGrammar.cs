namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>A generated body, with the <c>Content-Type</c> it is sent with, or null to send none.</summary>
internal sealed record DavBody(byte[] Bytes, string? ContentType, bool ExceedsLimit);

/// <summary>Chooses the body of a request from its method and the route it aims at.</summary>
internal static class DavBodyGrammar
{
    private const string Xml = "application/xml; charset=utf-8";

    private static readonly string[] WrongContentTypes =
    [
        "application/json", "text/plain", "multipart/form-data; boundary=davfuzz", "application/x-www-form-urlencoded",
        "text/xml; charset=ebcdic-cp-us", ";;;", "*/*", "text/calendar; component=vevent; charset=x-unknown", "application/xml; charset=utf-32",
    ];

    private static readonly string[] Reports =
    [
        DavXmlBodies.CalendarQuery, DavXmlBodies.CalendarMultiget, DavXmlBodies.AddressbookQuery, DavXmlBodies.AddressbookMultiget,
        DavXmlBodies.SyncCollection, DavXmlBodies.FreeBusyQuery, DavXmlBodies.PrincipalSearch,
    ];

    private static readonly string[] Everything =
    [
        .. Reports, DavXmlBodies.PropfindAllprop, DavXmlBodies.PropfindPropname, DavXmlBodies.PropfindProp, DavXmlBodies.ProppatchSet,
        DavXmlBodies.ProppatchRemove, DavXmlBodies.LockInfo, DavXmlBodies.Mkcalendar, DavXmlBodies.Mkcol,
    ];

    public static DavBody For(Random random, string method, DavTarget target, DavTargets targets, DavFuzzSettings settings)
    {
        var limit = LimitOf(method, target.Route, settings);
        if (random.Chance(settings.OversizedBodyPercent))
        {
            var size = limit + random.Next(1, Math.Max(2, limit));
            var oversized = random.Chance(50) ? random.Bytes(size) : DavXmlBodies.Fill(random, random.Pick(Everything), targets, size);
            return new DavBody(oversized, Xml, oversized.Length > limit);
        }

        var budget = Math.Min(limit, settings.PimBodyLimitBytes);
        var (bytes, contentType) = Choose(random, method, target.Family, targets, budget, settings);
        if (bytes.Length > 0 && random.Chance(10))
        {
            contentType = random.Pick(WrongContentTypes);
        }

        return new DavBody(bytes, bytes.Length == 0 ? null : contentType, bytes.Length > limit);
    }

    // Mirrors the body limits of the routes: PUT on WebDAV takes files (Tidhold:Files:MaximumUploadBytes), other WebDAV
    // requests take the account limit, calendars and contacts their own. The well-known addresses have none of their own.
    private static int LimitOf(string method, string route, DavFuzzSettings settings)
    {
        if (route.StartsWith("/dav-calendars", StringComparison.Ordinal) || route.StartsWith("/dav-contacts", StringComparison.Ordinal) || route.StartsWith("/dav-principal", StringComparison.Ordinal))
        {
            return settings.PimBodyLimitBytes;
        }

        var takesFiles = string.Equals(method, "PUT", StringComparison.Ordinal) && route.EndsWith("{path}", StringComparison.Ordinal);
        return takesFiles ? settings.PutBodyMaximumBytes : settings.DavBodyLimitBytes;
    }

    private static (byte[] Bytes, string? ContentType) Choose(Random random, string method, DavFamily family, DavTargets targets, int budget, DavFuzzSettings settings)
    {
        if (random.Chance(3))
        {
            return (random.Bytes(random.Next(0, 2048)), "application/octet-stream");
        }

        return method switch
        {
            "PROPFIND" => random.Chance(20) ? ([], null) : (Template(random, [DavXmlBodies.PropfindAllprop, DavXmlBodies.PropfindPropname, DavXmlBodies.PropfindProp], targets, budget), Xml),
            "PROPPATCH" => (Template(random, [DavXmlBodies.ProppatchSet, DavXmlBodies.ProppatchRemove], targets, budget), Xml),
            "LOCK" => random.Chance(25) ? ([], null) : (DavXmlBodies.Fill(random, DavXmlBodies.LockInfo, targets, budget), Xml),
            "REPORT" => (Template(random, Reports, targets, budget), Xml),
            "MKCALENDAR" => random.Chance(40) ? ([], null) : (DavXmlBodies.Fill(random, DavXmlBodies.Mkcalendar, targets, budget), Xml),
            "MKCOL" => random.Chance(70) ? ([], null) : (DavXmlBodies.Fill(random, DavXmlBodies.Mkcol, targets, budget), Xml),
            "PUT" => Put(random, family, settings),
            "POST" => random.Chance(50) ? (random.Bytes(random.Next(0, 4096)), "application/octet-stream") : (Template(random, Everything, targets, budget), Xml),
            _ => random.Chance(90) ? ([], null) : (Template(random, Everything, targets, budget), Xml),
        };
    }

    private static (byte[] Bytes, string? ContentType) Put(Random random, DavFamily family, DavFuzzSettings settings) => family switch
    {
        DavFamily.Calendars => (DavObjectBodies.Calendar(random, settings.PutBodyMaximumBytes), "text/calendar; charset=utf-8"),
        DavFamily.Contacts => (DavObjectBodies.Contact(random, settings.PutBodyMaximumBytes), "text/vcard; charset=utf-8"),
        DavFamily.Files or DavFamily.Shares => (DavObjectBodies.File(random, settings.PutBodyMaximumBytes), "application/octet-stream"),
        _ => random.Chance(50)
            ? (DavObjectBodies.Calendar(random, settings.PutBodyMaximumBytes), "text/calendar")
            : (DavObjectBodies.Contact(random, settings.PutBodyMaximumBytes), "text/vcard"),
    };

    private static byte[] Template(Random random, IReadOnlyList<string> templates, DavTargets targets, int budget) =>
        DavXmlBodies.Fill(random, random.Pick(templates), targets, budget);
}
