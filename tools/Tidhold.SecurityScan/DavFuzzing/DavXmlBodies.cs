using System.Globalization;
using System.Text;

namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>
/// The XML bodies of WebDAV (RFC 4918), CalDAV (RFC 4791), CardDAV (RFC 6352) and collection synchronization (RFC 6578),
/// filled with values drawn from the targets, then mutated now and then: truncated, nested deeply, with invalid UTF-8, huge
/// text, unknown namespaces, an internal entity that expands, or an external entity that names the canary file.
/// </summary>
internal static class DavXmlBodies
{
    private const string Declaration = """<?xml version="1.0" encoding="utf-8"?>""";
    private const string Namespaces = """xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav" xmlns:card="urn:ietf:params:xml:ns:carddav" xmlns:x="urn:davfuzz" """;
    private const int MutationPercent = 45;

    private static readonly string[] Times = ["20240101T000000Z", "20991231T235959Z", "19700101T000000Z", "00000000T000000Z", "99999999T999999Z", "20240101", "", "x", "20240230T250000Z"];

    public static string PropfindAllprop => $$"""<d:propfind {{Namespaces}}><d:allprop/><d:include><x:v>{value}</x:v></d:include></d:propfind>""";

    public static string PropfindPropname => $$"""<d:propfind {{Namespaces}}><d:propname/>{value}</d:propfind>""";

    public static string PropfindProp => $$"""
        <d:propfind {{Namespaces}}><d:prop><d:displayname/><d:getetag/><d:resourcetype/><d:getcontentlength/><d:getlastmodified/><d:lockdiscovery/><d:supportedlock/><d:current-user-principal/><d:principal-URL/><d:owner/><d:sync-token/><d:quota-available-bytes/><d:quota-used-bytes/><d:supported-report-set/><c:calendar-home-set/><c:supported-calendar-component-set/><card:addressbook-home-set/><x:v>{value}</x:v></d:prop></d:propfind>
        """;

    public static string ProppatchSet => $$"""<d:propertyupdate {{Namespaces}}><d:set><d:prop><d:displayname>{value}</d:displayname><x:note>{value}</x:note></d:prop></d:set></d:propertyupdate>""";

    public static string ProppatchRemove => $$"""<d:propertyupdate {{Namespaces}}><d:remove><d:prop><x:note/><d:displayname/></d:prop></d:remove><d:set><d:prop><c:calendar-description>{value}</c:calendar-description></d:prop></d:set></d:propertyupdate>""";

    public static string LockInfo => $$"""<d:lockinfo {{Namespaces}}><d:lockscope><d:{scope}/></d:lockscope><d:locktype><d:write/></d:locktype><d:owner><d:href>{value}</d:href></d:owner></d:lockinfo>""";

    public static string CalendarQuery => $$"""
        <c:calendar-query {{Namespaces}}><d:prop><d:getetag/><c:calendar-data><c:expand start="{start}" end="{end}"/></c:calendar-data></d:prop><c:filter><c:comp-filter name="VCALENDAR"><c:comp-filter name="{component}"><c:time-range start="{start}" end="{end}"/><c:prop-filter name="SUMMARY"><c:text-match collation="{collation}" match-type="contains">{value}</c:text-match></c:prop-filter></c:comp-filter></c:comp-filter></c:filter></c:calendar-query>
        """;

    public static string CalendarMultiget => $$"""<c:calendar-multiget {{Namespaces}}><d:prop><d:getetag/><c:calendar-data/></d:prop>{hrefs}<d:href>{value}</d:href></c:calendar-multiget>""";

    public static string AddressbookQuery => $$"""
        <card:addressbook-query {{Namespaces}}><d:prop><d:getetag/><card:address-data><card:prop name="FN"/><card:prop name="EMAIL"/></card:address-data></d:prop><card:filter test="{test}"><card:prop-filter name="FN"><card:text-match collation="{collation}" match-type="{match}">{value}</card:text-match></card:prop-filter><card:prop-filter name="EMAIL"><card:is-not-defined/></card:prop-filter></card:filter><card:limit><card:nresults>{count}</card:nresults></card:limit></card:addressbook-query>
        """;

    public static string AddressbookMultiget => $$"""<card:addressbook-multiget {{Namespaces}}><d:prop><d:getetag/><card:address-data/></d:prop>{hrefs}<d:href>{value}</d:href></card:addressbook-multiget>""";

    public static string SyncCollection => $$"""<d:sync-collection {{Namespaces}}><d:sync-token>{token}</d:sync-token><d:sync-level>{level}</d:sync-level><d:limit><d:nresults>{count}</d:nresults></d:limit><d:prop><d:getetag/><x:v>{value}</x:v></d:prop></d:sync-collection>""";

    public static string FreeBusyQuery => $$"""<c:free-busy-query {{Namespaces}}><c:time-range start="{start}" end="{end}"/><x:v>{value}</x:v></c:free-busy-query>""";

    public static string Mkcalendar => $$"""<c:mkcalendar {{Namespaces}}><d:set><d:prop><d:displayname>{value}</d:displayname><c:supported-calendar-component-set><c:comp name="{component}"/></c:supported-calendar-component-set></d:prop></d:set></c:mkcalendar>""";

    public static string Mkcol => $$"""<d:mkcol {{Namespaces}}><d:set><d:prop><d:resourcetype><d:collection/><card:addressbook/></d:resourcetype><d:displayname>{value}</d:displayname></d:prop></d:set></d:mkcol>""";

    public static string PrincipalSearch => $$"""<d:principal-property-search {{Namespaces}}><d:property-search><d:prop><d:displayname/></d:prop><d:match>{value}</d:match></d:property-search><d:prop><d:displayname/></d:prop></d:principal-property-search>""";

    /// <summary>A template filled with values drawn from the targets, mutated now and then, within <paramref name="budget"/> bytes when it can be.</summary>
    public static byte[] Fill(Random random, string template, DavTargets targets, int budget)
    {
        var mutate = random.Chance(MutationPercent);
        var mutation = mutate ? random.Next(10) : -1;
        var doctype = mutation switch
        {
            6 => InternalEntities(random),
            7 => ExternalEntity(random, targets.CanaryUri),
            _ => string.Empty,
        };
        var value = mutation switch
        {
            1 => Nested(random, budget),
            3 => new string('x', random.Next(budget / 4, Math.Max(budget / 4 + 1, budget - template.Length - 512))),
            6 => "&lol9;",
            7 => random.Chance(50) ? "&xxe;" : $"""<xi:include xmlns:xi="http://www.w3.org/2001/XInclude" href="{targets.CanaryUri}" parse="text"/>""",
            _ => Value(random, targets),
        };
        var text = new StringBuilder(Declaration).Append(doctype).Append(template)
            .Replace("{value}", value)
            .Replace("{hrefs}", Hrefs(random, targets))
            .Replace("{start}", random.Pick(Times))
            .Replace("{end}", random.Pick(Times))
            .Replace("{scope}", random.Pick(["exclusive", "shared", "unknown"]))
            .Replace("{component}", random.Pick(["VEVENT", "VTODO", "VJOURNAL", "VFREEBUSY", "VTIMEZONE", "X-UNKNOWN", ""]))
            .Replace("{collation}", random.Pick(["i;unicode-casemap", "i;ascii-casemap", "i;octet", "i;unknown"]))
            .Replace("{match}", random.Pick(["contains", "equals", "starts-with", "ends-with", "regex"]))
            .Replace("{test}", random.Pick(["anyof", "allof", "noneof"]))
            .Replace("{count}", random.Pick(["1", "10", "0", "-1", "99999999999", "x"]))
            .Replace("{level}", random.Pick(["1", "infinite", "2", ""]))
            .Replace("{token}", random.Pick(["", targets.Origin + "/sync/" + random.Word(1, 6), "urn:davfuzz:sync:1", random.Word(1, 40), "%00"]))
            .ToString();
        return Mutate(random, mutation, text);
    }

    private static string Value(Random random, DavTargets targets) => random.Next(7) switch
    {
        0 => random.Word(1, 30),
        1 => random.MarkedName(),
        2 => targets.CalendarPath + random.MarkedName() + ".ics",
        3 => DavPathGrammar.Elsewhere(random, targets),
        4 => "&amp;&lt;&gt;&#0;&#xD800;&#1114112;",
        5 => "<![CDATA[" + random.Word(1, 20) + "]]>",
        _ => string.Empty,
    };

    private static string Hrefs(Random random, DavTargets targets)
    {
        var count = random.Chance(95) ? random.Next(0, 20) : random.Next(990, 1100);
        var text = new StringBuilder();
        for (var index = 0; index < count; index++)
        {
            var href = random.Next(5) switch
            {
                0 => targets.CalendarPath + random.MarkedName() + ".ics",
                1 => targets.AddressBookPath + random.MarkedName() + ".vcf",
                2 => targets.Origin + targets.CalendarPath,
                3 => DavPathGrammar.Elsewhere(random, targets),
                _ => DavPathGrammar.Mutate(random, targets.CalendarPath + random.MarkedName()),
            };
            text.Append("<d:href>").Append(href.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)).Append("</d:href>");
        }

        return text.ToString();
    }

    private static string Nested(Random random, int budget)
    {
        const string open = "<x:n>";
        const string close = "</x:n>";
        var depth = random.Next(64, Math.Max(65, budget / (open.Length + close.Length)));
        return string.Concat(Enumerable.Repeat(open, depth)) + string.Concat(Enumerable.Repeat(close, depth));
    }

    // A small version of the billion laughs: enough to show an expansion that is not refused, without hurting the machine.
    private static string InternalEntities(Random random)
    {
        var levels = random.Next(3, 7);
        var text = new StringBuilder("<!DOCTYPE d [<!ENTITY lol0 \"lol\">");
        for (var level = 1; level <= 9; level++)
        {
            var reference = "&lol" + (level - 1).ToString(CultureInfo.InvariantCulture) + ";";
            var inner = level <= levels ? string.Concat(Enumerable.Repeat(reference, 10)) : reference;
            text.Append("<!ENTITY lol").Append(level.ToString(CultureInfo.InvariantCulture)).Append(" \"").Append(inner).Append("\">");
        }

        return text.Append("]>").ToString();
    }

    private static string ExternalEntity(Random random, string canary) => random.Next(4) switch
    {
        0 => $"""<!DOCTYPE d [<!ENTITY % p SYSTEM "{canary}"> %p; <!ENTITY xxe SYSTEM "{canary}">]>""",
        1 => $"""<!DOCTYPE d SYSTEM "{canary}">""",
        _ => $"""<!DOCTYPE d [<!ENTITY xxe SYSTEM "{canary}">]>""",
    };

    private static byte[] Mutate(Random random, int mutation, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(mutation switch
        {
            4 => text.Replace("\"DAV:\"", "\"urn:not-dav\"", StringComparison.Ordinal).Replace("xmlns:x=", "xmlns:x=\"\" xmlns:y=", StringComparison.Ordinal),
            8 => text.Replace("encoding=\"utf-8\"", random.Pick(["encoding=\"utf-16\"", "encoding=\"x-unknown\"", "encoding=\"ebcdic-cp-us\"", "version=\"9.9\""]), StringComparison.Ordinal),
            9 => text.Replace("<d:", "<", StringComparison.Ordinal).Replace("</d:", "</", StringComparison.Ordinal),
            _ => text,
        });
        return mutation switch
        {
            0 => bytes[..random.Next(bytes.Length)],
            2 => InsertInvalidUtf8(random, bytes),
            5 => [.. bytes, .. random.Bytes(random.Next(1, 256))],
            _ => bytes,
        };
    }

    private static byte[] InsertInvalidUtf8(Random random, byte[] bytes)
    {
        byte[][] sequences = [[0xC3, 0x28], [0xFF], [0xC0, 0xAE], [0xED, 0xA0, 0x80], [0xF4, 0x90, 0x80, 0x80], [0x00], [0xE2, 0x82]];
        var at = random.Next(bytes.Length + 1);
        return [.. bytes[..at], .. random.Pick(sequences), .. bytes[at..]];
    }
}
