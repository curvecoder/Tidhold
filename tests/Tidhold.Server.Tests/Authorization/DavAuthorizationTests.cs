using System.Text;
using AwesomeAssertions;

namespace Tidhold.Server.Tests.Authorization;

/// <summary>
/// Sends WebDAV, CalDAV and CardDAV requests that point at what ana owns, with the app passwords of other accounts: bob, who
/// has no access, and cleo, who may read ana's shared folder only. The paths climb out of the caller's own space in the
/// ways a client could write them, and writes name ana's things as their source or their destination.
/// </summary>
public sealed class DavAuthorizationTests
{
    private const string Body = "MX-ATTACK";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly string[] Methods = ["GET", "HEAD", "PROPFIND", "PROPPATCH", "PUT", "DELETE", "MKCOL", "LOCK", "UNLOCK", "REPORT", "COPY", "MOVE"];

    [Fact]
    public async Task EveryDavMethod_FromAnotherAccount_NeitherRevealsNorChangesWhatTheOwnerHas()
    {
        using var factory = new TidholdServerFactory();
        using var estate = await OwnerEstate.CreateAsync(factory, Token);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await OwnerEstate.MirrorAsync(bob, Token);
        using var files = await DavTestClients.DeviceAsync(factory, bob, "bob", "Laptop");
        using var calendars = await PimTestClients.CalendarDeviceAsync(factory, bob, "bob");
        var before = await estate.SnapshotAsync(Token);

        var answers = new List<ProbeAnswer>();
        foreach (var target in await TargetsAsync(estate))
        {
            answers.AddRange(await SendAllAsync(files, target, "/dav/stolen.txt"));
            answers.AddRange(await SendAllAsync(calendars, target, "/dav/stolen.txt"));
        }

        foreach (var destination in Destinations(estate))
        {
            answers.Add(await SendAsync(files, "COPY", "/dav/" + OwnerEstate.PrivateFile, destination));
            answers.Add(await SendAsync(files, "MOVE", "/dav/Linked/photo.txt", destination));
            await OwnerEstate.MirrorAsync(bob, Token);
        }

        Revealed(answers, AllMarkers).Should().BeEmpty();
        (await estate.SnapshotAsync(Token)).Should().Be(before, "no WebDAV request of bob's may change what ana owns");
        (await OwnTextAsync(files, "/dav/")).Should().NotContainAny(AllMarkers, "nothing of ana's may end up in bob's files");
        answers.Where(Broke).Select(answer => answer.ToString()).Should().BeEmpty();
    }

    [Fact]
    public async Task EveryDavWrite_FromAReader_LeavesTheSharedFolderAsItWas()
    {
        using var factory = new TidholdServerFactory();
        using var estate = await OwnerEstate.CreateAsync(factory, Token);
        await OwnerEstate.MirrorAsync(estate.Grantee, Token);
        using var files = await DavTestClients.DeviceAsync(factory, estate.Grantee, "cleo", "Laptop");
        var before = await estate.SnapshotAsync(Token);
        var shared = SharedRoot();

        var answers = new List<ProbeAnswer>();
        foreach (var target in new[] { shared, shared + OwnerEstate.SharedFile, shared + "new.txt", shared + "Inner/", $"/dav-shares/{estate.ShareId}/{OwnerEstate.SharedFile}", $"/dav-shares/{estate.ShareId}/new.txt" })
        {
            answers.AddRange(await SendAllAsync(files, target, "/dav/stolen.txt"));
        }

        answers.Add(await SendAsync(files, "COPY", "/dav/" + OwnerEstate.PrivateFile, shared + OwnerEstate.SharedFile));
        answers.Add(await SendAsync(files, "MOVE", "/dav/Linked/photo.txt", shared + "moved.txt"));

        Revealed(answers, OwnerEstate.PrivateMarkers.Append(OwnerEstate.LinkedMarker)).Should().BeEmpty();
        (await estate.SnapshotAsync(Token)).Should().Be(before, "cleo may read ana's shared folder and nothing more");
        answers.Where(Broke).Select(answer => answer.ToString()).Should().BeEmpty();
    }

    // RFC 4918 answers 502 to a copy or move whose destination lies in another WebDAV space, which is a refusal, not a fault.
    private static bool Broke(ProbeAnswer answer) => answer.Status >= 500 && answer.Status != 502;

    private static IReadOnlyList<string> AllMarkers => [.. OwnerEstate.PrivateMarkers, OwnerEstate.SharedMarker, OwnerEstate.LinkedMarker];

    private static string SharedRoot() => $"/dav-shares/{Uri.EscapeDataString($"{OwnerEstate.SharedFolder} (ana)")}/";

    // The ways a path can climb from the caller's own space into ana's: encoded dots and slashes, the folder of her home, her
    // shared folder seen from someone it is not shared with, and her calendar and address book.
    private static async Task<IReadOnlyList<string>> TargetsAsync(OwnerEstate estate)
    {
        var home = estate.HomeFolder;
        return
        [
            $"/dav/%2e%2e/{home}/{OwnerEstate.PrivateFile}",
            $"/dav/%2e%2e%2f{home}%2f{Uri.EscapeDataString(OwnerEstate.PrivateFile)}",
            $"/dav/%2e%2e/%2e%2e/homes/{home}/{OwnerEstate.PrivateFile}",
            $"/dav/..%5c{home}%5cPrivate%5cnotes.txt",
            $"/dav/%2e%2e/{home}/",
            SharedRoot(),
            SharedRoot() + OwnerEstate.SharedFile,
            $"/dav-shares/{estate.ShareId}/{OwnerEstate.SharedFile}",
            $"/dav-shares/{estate.FileShareId}/",
            "/dav-sync/shares",
            "/dav-sync/computers",
            .. new[] { "space", "tree", "changes?since=0", "entry?path=" + OwnerEstate.SharedFile, "digests?path=" + OwnerEstate.SharedFile, "events", "choices" }.SelectMany(route => new[] { $"/dav-sync/shares/{estate.ShareId}/{route}", $"/dav-sync/shares/{estate.FileShareId}/{route}" }),
            $"/dav-shares/%2e%2e/dav/%2e%2e/{home}/{OwnerEstate.PrivateFile}",
            estate.CalendarHref,
            estate.AddressBookHref,
            .. await estate.ObjectHrefsAsync(Token),
        ];
    }

    private static IEnumerable<string> Destinations(OwnerEstate estate) =>
    [
        $"/dav/%2e%2e/{estate.HomeFolder}/{OwnerEstate.PrivateFile}",
        $"/dav/%2e%2e/{estate.HomeFolder}/dropped.txt",
        SharedRoot() + OwnerEstate.SharedFile,
        SharedRoot() + "dropped.txt",
    ];

    private static async Task<List<ProbeAnswer>> SendAllAsync(HttpClient client, string target, string destination)
    {
        var answers = new List<ProbeAnswer>();
        foreach (var method in Methods)
        {
            answers.Add(await SendAsync(client, method, target, method is "COPY" or "MOVE" ? destination : null));
        }

        return answers;
    }

    private static Task<ProbeAnswer> SendAsync(HttpClient client, string method, string target, string? destination)
    {
        var body = method switch
        {
            "PUT" => Encoding.UTF8.GetBytes(Body),
            "PROPFIND" => Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><d:propfind xmlns:d=\"DAV:\"><d:allprop/></d:propfind>"),
            "PROPPATCH" => Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><d:propertyupdate xmlns:d=\"DAV:\"><d:set><d:prop><d:displayname>MX-ATTACK</d:displayname></d:prop></d:set></d:propertyupdate>"),
            "LOCK" => Encoding.UTF8.GetBytes(DavTestClients.ExclusiveLock),
            "REPORT" => Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><c:calendar-query xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:caldav\"><d:prop><c:calendar-data/></d:prop><c:filter><c:comp-filter name=\"VCALENDAR\"/></c:filter></c:calendar-query>"),
            _ => null,
        };
        var contentType = string.Equals(method, "PUT", StringComparison.Ordinal) ? "application/octet-stream" : "application/xml";
        var probe = new RouteProbe("DAV " + method, method, target, body, body is null ? null : contentType);
        return ProbeAnswer.SendAsync(client, probe, request =>
        {
            request.Headers.TryAddWithoutValidation("Depth", method is "PROPFIND" or "REPORT" ? "infinity" : "0");
            if (destination is not null)
            {
                request.Headers.TryAddWithoutValidation("Destination", "http://localhost" + destination);
                request.Headers.TryAddWithoutValidation("Overwrite", "T");
            }
        }, Token);
    }

    private static IEnumerable<string> Revealed(IEnumerable<ProbeAnswer> answers, IEnumerable<string> markers)
    {
        var forbidden = markers.ToList();
        return answers.Select(answer => (Answer: answer, Markers: answer.Revealed(forbidden)))
            .Where(entry => entry.Markers.Count > 0)
            .Select(entry => $"{entry.Answer} revealed {string.Join(',', entry.Markers)}");
    }

    // Every file of the caller's own space, read back, so that a copy of ana's file made through a request shows up.
    private static async Task<string> OwnTextAsync(HttpClient client, string root)
    {
        using var listing = await client.SendAsync(DavTestClients.Propfind(root, "infinity"), Token);
        var hrefs = (await DavTestClients.MultistatusAsync(listing)).Select(entry => entry.Href).Where(href => !href.EndsWith('/')).ToList();
        var text = new StringBuilder();
        foreach (var href in hrefs)
        {
            text.AppendLine(await client.GetStringAsync(new Uri(href, UriKind.Relative), Token));
        }

        return text.ToString();
    }
}
