using System.Globalization;
using System.Text;

namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>The route families of WebDAV, CalDAV and CardDAV, each signed in with its own scope of app password.</summary>
internal enum DavFamily
{
    Files,
    Shares,
    Calendars,
    Contacts,
    Principal,
    WellKnown,
}

/// <summary>A path aimed at a route, before mutation.</summary>
internal sealed record DavTarget(DavFamily Family, string Path, string Route);

/// <summary>
/// The paths of the real routes (src/Tidhold.Server/Dav/DavRegistration.cs and Calendars/CalendarRegistration.cs), and the
/// mutations that try to leave them: dot segments, plain or escaped, escaped separators, backslashes, null bytes, doubled
/// slashes, very long segments, unicode and invalid UTF-8.
/// </summary>
internal static class DavPathGrammar
{
    private const int MutationPercent = 40;

    private static readonly string[] UnicodeSegments =
    [
        "é", "日本語", "\u202Egnp.exe", "ﬁle", "e\u0301", "😀", "\u00A0", "Ω", "İ", "ß",
    ];

    // Escapes that decode to nothing valid, or to a dot or a slash through an overlong form.
    private static readonly string[] InvalidUtf8Segments = ["%c0%ae%c0%ae", "%c0%af", "%ff%fe", "%e0%80%ae", "%ed%a0%80", "%80"];

    public static DavTarget Pick(Random random, DavTargets targets) => random.Next(100) switch
    {
        < 40 => Files(random, targets),
        < 50 => Shares(random, targets),
        < 70 => Collection(random, DavFamily.Calendars, "/dav-calendars", targets.CalendarPath, ".ics"),
        < 88 => Collection(random, DavFamily.Contacts, "/dav-contacts", targets.AddressBookPath, ".vcf"),
        < 95 => new DavTarget(DavFamily.Principal, random.Pick(["/dav-principal/", "/dav-principal", "/dav-principal/" + random.MarkedName()]), "/dav-principal/"),
        _ => new DavTarget(DavFamily.WellKnown, random.Pick(["/.well-known/caldav", "/.well-known/carddav", "/.well-known/caldav/"]), "/.well-known/{service}"),
    };

    /// <summary>Mutates the path of <paramref name="target"/> now and then, keeping its route so findings stay grouped by what was aimed at.</summary>
    public static string Mutate(Random random, string path)
    {
        if (!random.Chance(MutationPercent))
        {
            return path;
        }

        var mutated = path;
        var count = random.Next(1, 3);
        for (var index = 0; index < count; index++)
        {
            mutated = MutateOnce(random, mutated);
        }

        return mutated;
    }

    /// <summary>A path below another route than the one aimed at, used by <c>Destination</c> and by the hrefs of reports.</summary>
    public static string Elsewhere(Random random, DavTargets targets) => random.Next(6) switch
    {
        0 => "/dav-shares/" + random.Pick(targets.ShareNames) + "/" + random.MarkedName(),
        1 => "/dav-calendars/" + random.GuidText() + "/" + random.MarkedName() + ".ics",
        2 => "/dav-contacts/" + random.GuidText() + "/",
        3 => "/dav/" + random.Pick(["%2e%2e/%2e%2e/", "../../", "..%5c..%5c", "%c0%ae%c0%ae/"]) + random.MarkedName(),
        4 => "/api/files/content?path=" + random.MarkedName(),
        _ => "/" + random.MarkedName(),
    };

    private static DavTarget Files(Random random, DavTargets targets)
    {
        var path = random.Next(9) switch
        {
            0 => "/dav/",
            1 => "/dav",
            2 => $"/dav/{targets.Folder}/",
            3 or 4 => $"/dav/{targets.File}",
            5 => $"/dav/{targets.Folder}/{random.MarkedName()}.txt",
            6 => $"/dav/{random.MarkedName()}/",
            7 => $"/dav/{targets.Folder}/{random.MarkedName()}/{random.MarkedName()}",
            _ => $"/dav/{Escape(random.Pick(UnicodeSegments))}/{random.MarkedName()}",
        };
        return new DavTarget(DavFamily.Files, path, "/dav/{path}");
    }

    private static DavTarget Shares(Random random, DavTargets targets)
    {
        if (random.Chance(25))
        {
            return new DavTarget(DavFamily.Shares, random.Pick(["/dav-shares/", "/dav-shares"]), "/dav-shares/");
        }

        var share = random.Chance(80) ? random.Pick(targets.ShareNames) : random.Pick([random.MarkedName(), "..", "%2e%2e", "%2f", "%20", "%00"]);
        var rest = random.Pick(["", targets.File, random.MarkedName() + ".txt", random.MarkedName() + "/"]);
        return new DavTarget(DavFamily.Shares, $"/dav-shares/{share}/{rest}", "/dav-shares/{share}/{path}");
    }

    private static DavTarget Collection(Random random, DavFamily family, string root, string collection, string extension)
    {
        var home = root + "/";
        var known = collection.Length > 0 ? collection : $"{home}{random.GuidText()}/";
        return random.Next(10) switch
        {
            0 => new DavTarget(family, random.Pick([home, root]), home),
            1 => new DavTarget(family, $"{home}{random.GuidText()}/", home + "{collection}/"),
            < 5 => new DavTarget(family, known, home + "{collection}/"),
            8 => new DavTarget(family, $"{known}{random.MarkedName()}/{random.MarkedName()}{extension}", home + "{collection}/{object}"),
            _ => new DavTarget(family, $"{known}{random.MarkedName()}{extension}", home + "{collection}/{object}"),
        };
    }

    private static string MutateOnce(Random random, string path) => random.Next(12) switch
    {
        0 => InsertAfterRoot(path, string.Concat(Enumerable.Repeat("%2e%2e/", random.Next(1, 6)))),
        1 => InsertAfterRoot(path, string.Concat(Enumerable.Repeat("../", random.Next(1, 6)))),
        2 => ReplaceOneSlash(random, path, random.Pick(["%2f", "%2F", "%252f"])),
        3 => InsertAfterRoot(path, random.Pick(["%5c..%5c", "..\\..\\", "\\", "%5c"])),
        4 => path + random.Pick(["%00", "%00.txt", "%00/", "%0a", "%0d%0a"]),
        5 => path.Replace("/", "//", StringComparison.Ordinal),
        6 => path.TrimEnd('/') + "/" + new string('a', random.Next(256, 8192)),
        7 => path.TrimEnd('/') + "/" + Escape(random.Pick(UnicodeSegments)) + random.Pick(InvalidUtf8Segments),
        8 => InsertAfterRoot(path, random.Pick(["./", "%2e/", ".%2e/", "%2e./", "...", "....//"])),
        9 => path.ToUpperInvariant(),
        10 => path + random.Pick(["?", "?path=..%2f..%2f", ";type=a", "#fragment", "?" + new string('q', random.Next(100, 4000))]),
        _ => ReplaceOneSlash(random, path, random.Pick(["/%2e%2e/", "/./", "/%2e/", "/../"])),
    };

    private static string InsertAfterRoot(string path, string inserted)
    {
        var second = path.IndexOf('/', 1);
        return second < 0 ? path + "/" + inserted : path[..(second + 1)] + inserted + path[(second + 1)..];
    }

    private static string ReplaceOneSlash(Random random, string path, string replacement)
    {
        var slashes = Enumerable.Range(1, Math.Max(0, path.Length - 1)).Where(index => path[index] == '/').ToList();
        if (slashes.Count == 0)
        {
            return path + replacement;
        }

        var at = random.Pick(slashes);
        return path[..at] + replacement + path[(at + 1)..];
    }

    // The request line holds ASCII only: anything else goes as escaped UTF-8, as a client sends it.
    private static string Escape(string segment)
    {
        var text = new StringBuilder();
        foreach (var value in Encoding.UTF8.GetBytes(segment))
        {
            if (value is > 0x20 and < 0x7F and not (byte)'%' and not (byte)'/')
            {
                text.Append((char)value);
            }
            else
            {
                text.Append('%').Append(value.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return text.ToString();
    }
}
