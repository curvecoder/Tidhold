using System.Globalization;
using System.Security.Cryptography;

namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>
/// Requests to the routes of synchronisation clients (src/Tidhold.Server/Sync/SyncRegistration.cs): listings, changes, and
/// uploads in parts. The event stream is left out, because it stays open by design and would count as a hang.
/// </summary>
internal static class DavSyncGrammar
{
    private const string Uploads = "/dav-sync/uploads";
    private const string OneUpload = Uploads + "/{id}";

    // Few sizes, so that a part often completes the upload it is sent to and the file is published.
    private static readonly int[] Sizes = [1, 16, 1024];

    private static readonly string[] OddNumbers = ["0", "-1", "9223372036854775807", "9223372036854775808", "1e3", "0x10", "", "NaN", "+1"];

    private static readonly string[] OddPaths =
    [
        "", "/", ".", "..", "../../etc/passwd", "..\\..\\windows", "a//b", "a/./b", "nul", "a\0b", "a\nb", "\u202Egnp.exe", "e\u0301", "\uFFFD", ".tidhold",
    ];

    public static DavRequest Next(Random random, int number, DavTargets targets, DavFuzzSettings settings)
    {
        var (method, path, route, body) = Pick(random, targets, settings);
        var headers = DavHeaderGrammar.For(random, method, path, targets);
        if (body.Length > 0)
        {
            headers.Add(new DavHeader("Content-Type", "application/octet-stream"));
        }

        if (string.Equals(method, "PUT", StringComparison.Ordinal))
        {
            headers.Add(new DavHeader("Tidhold-Sha256", Digest(random, body)));
        }

        if (random.Chance(string.Equals(method, "POST", StringComparison.Ordinal) ? 50 : 3))
        {
            headers.Add(new DavHeader("Tidhold-Modified-At", random.Pick([
                "2026-01-02T03:04:05.0000000+00:00", "0001-01-01T00:00:00.0000000+14:00", "9999-12-31T23:59:59.9999999-14:00", "2026-13-45", "0", random.Word(1, 200)])));
        }

        return new DavRequest(number, method, path, route, headers, body, DavCredential.Files, string.Empty, ExceedsLimit: false);
    }

    private static (string Method, string Path, string Route, byte[] Body) Pick(Random random, DavTargets targets, DavFuzzSettings settings)
    {
        var upload = $"{Uploads}/{UploadId(random, targets)}";
        return random.Next(100) switch
        {
            < 4 => ("GET", "/dav-sync/space", "/dav-sync/space", []),
            < 14 => ("GET", "/dav-sync/tree" + Query("path", PathValue(random, targets)), "/dav-sync/tree", []),
            < 28 => ("GET", "/dav-sync/changes" + Query("since", Cursor(random)), "/dav-sync/changes", []),
            < 38 => ("GET", "/dav-sync/entry" + Query("path", PathValue(random, targets)), "/dav-sync/entry", []),
            < 55 => ("POST", Uploads + Query("path", PathValue(random, targets)) + "&size=" + Uri.EscapeDataString(Number(random)), Uploads, []),
            < 61 => ("GET", upload, OneUpload, []),
            < 78 => ("PUT", upload + "?offset=" + Uri.EscapeDataString(random.Chance(70) ? "0" : Number(random)), OneUpload, Part(random, settings)),
            < 90 => ("POST", upload + "/publish", OneUpload + "/publish", []),
            < 95 => ("DELETE", upload, OneUpload, []),
            _ => (random.Pick(["PATCH", "PROPFIND", "OPTIONS", "HEAD"]), DavPathGrammar.Mutate(random, upload), OneUpload, []),
        };
    }

    private static string Query(string name, string value) => $"?{name}={Uri.EscapeDataString(value)}";

    private static string PathValue(Random random, DavTargets targets) => random.Next(9) switch
    {
        0 => targets.Folder,
        1 => targets.File,
        2 or 3 => $"{targets.Folder}/{random.MarkedName()}",
        4 => string.Join('/', Enumerable.Repeat(random.MarkedName(), random.Next(2, 300))),
        5 => random.MarkedName() + new string('a', random.Next(1, 4000)),
        6 => random.Pick(["/", "C:", "\\\\"]) + random.MarkedName(),
        _ => random.Pick(OddPaths),
    };

    private static string Cursor(Random random) => random.Next(4) switch
    {
        0 => $"{random.Next(1, 500).ToString(CultureInfo.InvariantCulture)}-{random.GuidText()}",
        1 => $"{random.Pick(OddNumbers)}-{random.GuidText()}",
        2 => new string('9', random.Next(1, 4000)),
        _ => random.Pick(["", "-", "1", "1-", "-1-1", "a-b", "1.1", "%", "' OR 1=1 --"]),
    };

    private static string Number(Random random) =>
        random.Chance(80) ? random.Pick(Sizes).ToString(CultureInfo.InvariantCulture) : random.Pick(OddNumbers);

    private static byte[] Part(Random random, DavFuzzSettings settings) =>
        random.Bytes(random.Chance(85) ? random.Pick(Sizes) : random.Next(0, settings.PutBodyMaximumBytes));

    private static string Digest(Random random, byte[] body)
    {
        var real = Convert.ToBase64String(SHA256.HashData(body));
        return random.Chance(85) ? real : random.Pick(["", "AAAA", "not base64", real[..^4], Convert.ToHexString(SHA256.HashData(body)), Convert.ToBase64String(new byte[32])]);
    }

    // Draws the same numbers whether or not the server began an upload, so that a seed gives the same run on any instance.
    private static string UploadId(Random random, DavTargets targets)
    {
        var reuse = random.Chance(80);
        var position = random.Next(int.MaxValue);
        var made = random.Chance(70) ? random.GuidText() : random.Pick(["..", "%2e%2e", "0", "00000000-0000-0000-0000-000000000000", "{id}", "%00"]);
        return reuse && targets.UploadIds.Count > 0 ? targets.UploadIds[^((position % targets.UploadIds.Count) + 1)] : made;
    }
}
