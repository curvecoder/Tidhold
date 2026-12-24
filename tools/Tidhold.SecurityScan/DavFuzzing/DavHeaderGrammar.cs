using System.Globalization;

namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>
/// The WebDAV headers a request may carry (RFC 4918 section 10, RFC 7232, RFC 7233), with valid values most of the time and
/// garbage the rest. Values never hold a line break or a null character: HttpClient refuses them before they leave.
/// </summary>
internal static class DavHeaderGrammar
{
    private static readonly string[] GarbageValues = ["", " ", "\t", "()", "<>", "%00", "\"", "\\", "*", "-1", "99999999999999999999", "%ff", "=?utf-8?q?=C3=A9?="];

    public static List<DavHeader> For(Random random, string method, string path, DavTargets targets)
    {
        var headers = new List<DavHeader>();
        if (random.Chance(method is "PROPFIND" or "REPORT" or "COPY" or "MOVE" or "LOCK" or "DELETE" ? 60 : 10))
        {
            headers.Add(new DavHeader("Depth", random.Chance(85) ? random.Pick(["0", "1", "infinity"]) : random.Pick(["2", "Infinity", "1,0", "0 ", "one", .. GarbageValues])));
        }

        if (random.Chance(method is "COPY" or "MOVE" ? 90 : 3))
        {
            headers.Add(new DavHeader("Destination", Destination(random, path, targets)));
        }

        if (random.Chance(method is "COPY" or "MOVE" ? 40 : 3))
        {
            headers.Add(new DavHeader("Overwrite", random.Pick(["T", "F", "t", "f", "TF", "x", ""])));
        }

        if (random.Chance(method is "PUT" or "DELETE" or "PROPPATCH" or "MOVE" or "COPY" or "LOCK" or "UNLOCK" ? 30 : 5))
        {
            headers.Add(new DavHeader("If", If(random, path, targets)));
        }

        AddLockHeaders(random, method, targets, headers);
        AddConditionHeaders(random, method, headers);
        return headers;
    }

    /// <summary>A lock token the server handed out, or one it never did.</summary>
    public static string LockToken(Random random, DavTargets targets)
    {
        // Every branch draws the same numbers, so that the tokens the server happened to hand out never shift the requests
        // that follow: a seed gives the same run on any instance.
        var reuse = random.Chance(60);
        var position = random.Next(int.MaxValue);
        var made = random.Pick(["opaquelocktoken:", "urn:uuid:", "DAV:no-lock", "", "opaquelocktoken:../"]) + random.GuidText();
        return reuse && targets.LockTokens.Count > 0 ? targets.LockTokens[position % targets.LockTokens.Count] : made;
    }

    private static string Destination(Random random, string path, DavTargets targets) => random.Next(9) switch
    {
        0 or 1 => $"/dav/{targets.Folder}/{random.MarkedName()}",
        2 => $"{targets.Origin}/dav/{random.MarkedName()}.txt",
        3 => $"https://other.invalid/dav/{random.MarkedName()}",
        4 => DavPathGrammar.Elsewhere(random, targets),
        5 => targets.Origin + DavPathGrammar.Mutate(random, $"/dav/{targets.Folder}/{random.MarkedName()}"),
        6 => path,
        7 => random.Pick(["/dav/", "/dav", "/", "dav/x", "//other.invalid/dav/x", "file:///" + random.MarkedName(), "https://[", "::"]),
        _ => random.Pick(GarbageValues),
    };

    private static string If(Random random, string path, DavTargets targets)
    {
        var token = LockToken(random, targets);
        return random.Next(9) switch
        {
            0 => $"(<{token}>)",
            1 => $"<{targets.Origin}{path}> (<{token}>)",
            2 => $"(Not <{token}>)",
            3 => $"([\"{random.Word(4, 16)}\"])",
            4 => "(<DAV:no-lock>)",
            5 => $"(<{token}> [W/\"{random.Word(1, 8)}\"]) (Not <DAV:no-lock>)",
            6 => $"<{DavPathGrammar.Elsewhere(random, targets)}> (<{token}>)",
            7 => string.Concat(Enumerable.Repeat("(", random.Next(1, 500))) + token,
            _ => random.Pick(["((((", "<", ">", "(<>)", "Not", "(Not)", "[", "<a> <b>", .. GarbageValues]),
        };
    }

    private static void AddLockHeaders(Random random, string method, DavTargets targets, List<DavHeader> headers)
    {
        if (random.Chance(string.Equals(method, "UNLOCK", StringComparison.Ordinal) ? 90 : 3))
        {
            var token = LockToken(random, targets);
            headers.Add(new DavHeader("Lock-Token", random.Chance(80) ? $"<{token}>" : random.Pick([token, $"<{token}", "<>", .. GarbageValues])));
        }

        if (random.Chance(string.Equals(method, "LOCK", StringComparison.Ordinal) ? 50 : 2))
        {
            headers.Add(new DavHeader("Timeout", random.Pick([
                "Second-60", "Infinite", "Second-4100000000", "Infinite, Second-4100000000", "Second-0", "Second--1",
                "Second-99999999999999999999", "Second-", "Minute-5", .. GarbageValues])));
        }
    }

    private static void AddConditionHeaders(Random random, string method, List<DavHeader> headers)
    {
        if (random.Chance(method is "GET" or "HEAD" ? 25 : 2))
        {
            var size = random.Next(0, 100000).ToString(CultureInfo.InvariantCulture);
            headers.Add(new DavHeader("Range", random.Pick([
                "bytes=0-10", "bytes=-5", $"bytes={size}-", "bytes=10-0", "bytes=0-0,1-1,2-2,3-3,4-4,5-5", "bytes=99999999999999999999-",
                "bytes=" + string.Join(',', Enumerable.Repeat("0-", random.Next(2, 400))), "items=0-1", "bytes=", .. GarbageValues])));
        }

        if (random.Chance(method is "PUT" or "DELETE" or "GET" or "PROPPATCH" or "MOVE" ? 15 : 2))
        {
            headers.Add(new DavHeader(random.Pick(["If-Match", "If-None-Match"]), random.Pick([
                "*", $"\"{random.Word(4, 32)}\"", $"W/\"{random.Word(4, 32)}\"", "\"a\", \"b\"", "W/", .. GarbageValues])));
        }

        if (random.Chance(5))
        {
            headers.Add(new DavHeader(random.Pick(["Prefer", "Brief", "If-Modified-Since", "If-Unmodified-Since", "If-Schedule-Tag-Match"]), random.Pick([
                "return=minimal", "t", "Thu, 01 Jan 1970 00:00:00 GMT", "Fri, 31 Dec 9999 23:59:59 GMT", .. GarbageValues])));
        }
    }
}
