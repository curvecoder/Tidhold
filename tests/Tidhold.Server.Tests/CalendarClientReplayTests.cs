using System.Net;
using System.Text;
using AwesomeAssertions;
using static Tidhold.Server.Tests.PimTestClients;

namespace Tidhold.Server.Tests;

/// <summary>
/// The requests DAVx5, Thunderbird and the Apple clients send, in their order, replayed against the server: discovery from
/// the server address, the listing of the homes, a first sync, a new object and the next sync (ADR 0045). The bodies keep
/// the namespaces and properties these clients ask for, including the ones the server does not know.
/// </summary>
public sealed class CalendarClientReplayTests
{
    private const string Ical = "http://apple.com/ns/ical/";
    private const string Server = "http://calendarserver.org/ns/";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Davx5_WhenItFindsSyncsAndAddsAnEvent_SeesItsChangeInTheNextSync()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;

        // Discovery from the server address: the well-known address, then the principal it leads to.
        const string discovery =
            """<?xml version='1.0' encoding='UTF-8' ?><propfind xmlns="DAV:" xmlns:CAL="urn:ietf:params:xml:ns:caldav" xmlns:CARD="urn:ietf:params:xml:ns:carddav"><prop><resourcetype /><displayname /><CARD:addressbook-description /><CARD:addressbook-home-set /><CAL:calendar-description /><CAL:calendar-home-set /><current-user-principal /></prop></propfind>""";
        var principal = await FollowWellKnownAsync(client, "/.well-known/caldav", discovery);
        Found(principal, WebDav + "current-user-principal").Value.Should().Be("/dav-principal/");

        using var homeSets = await client.SendAsync(Propfind("/dav-principal/", "0", """<?xml version='1.0' encoding='UTF-8' ?><propfind xmlns="DAV:" xmlns:CAL="urn:ietf:params:xml:ns:caldav"><prop><CAL:calendar-home-set /><CAL:calendar-user-address-set /><group-membership /><displayname /></prop></propfind>"""), Token);
        Found(ResponseOf(await MultistatusAsync(homeSets), "/dav-principal/"), CalDav + "calendar-home-set").Value.Should().Be("/dav-calendars/");

        var listing =
            $"""<?xml version='1.0' encoding='UTF-8' ?><propfind xmlns="DAV:" xmlns:CAL="urn:ietf:params:xml:ns:caldav" xmlns:CS="{Server}" xmlns:ICAL="{Ical}"><prop><resourcetype /><displayname /><owner /><current-user-privilege-set /><CS:source /><CAL:calendar-description /><ICAL:calendar-color /><CAL:supported-calendar-component-set /><CAL:calendar-timezone /><CAL:calendar-timezone-id /></prop></propfind>""";
        using var home = await client.SendAsync(Propfind("/dav-calendars/", "1", listing), Token);
        var homeDocument = await MultistatusAsync(home);
        var calendar = Hrefs(homeDocument).Single(href => !string.Equals(href, "/dav-calendars/", StringComparison.Ordinal));
        Found(ResponseOf(homeDocument, calendar), WebDav + "current-user-privilege-set").Descendants(WebDav + "write-content").Should().ContainSingle();

        using var collection = await client.SendAsync(Propfind(calendar, "0", $"""<?xml version='1.0' encoding='UTF-8' ?><propfind xmlns="DAV:" xmlns:CAL="urn:ietf:params:xml:ns:caldav" xmlns:CS="{Server}"><prop><CAL:supported-calendar-component-set /><supported-report-set /><CS:getctag /><sync-token /></prop></propfind>"""), Token);
        var reports = Found(ResponseOf(await MultistatusAsync(collection), calendar), WebDav + "supported-report-set").Descendants().Select(element => element.Name.LocalName).ToList();
        reports.Should().Contain("sync-collection").And.Contain("calendar-multiget");

        var token = await SyncAsync(client, calendar, string.Empty, "<getcontenttype /><getetag />", expected: []);

        // A new event, written as DAVx5 does: a random name, If-None-Match and the charset in the type.
        var name = $"{Guid.NewGuid()}.ics";
        using var put = new HttpRequestMessage(HttpMethod.Put, calendar + name) { Content = new StringContent(Event("davx5-1"), Encoding.UTF8) };
        put.Content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse("text/calendar; charset=utf-8");
        put.Headers.TryAddWithoutValidation("If-None-Match", "*");
        using var created = await client.SendAsync(put, Token);
        created.StatusCode.Should().Be(HttpStatusCode.Created);

        await SyncAsync(client, calendar, token, "<getcontenttype /><getetag />", expected: [calendar + name]);
        var multiget =
            $"""<?xml version='1.0' encoding='UTF-8' ?><CAL:calendar-multiget xmlns="DAV:" xmlns:CAL="urn:ietf:params:xml:ns:caldav"><prop><getcontenttype /><getetag /><CAL:schedule-tag /><CAL:calendar-data /></prop><href>{calendar}{name}</href></CAL:calendar-multiget>""";
        using var read = await client.SendAsync(Report(calendar, multiget), Token);
        var entry = ResponseOf(await MultistatusAsync(read), calendar + name);
        Found(entry, CalDav + "calendar-data").Value.Should().Contain("UID:davx5-1");
        Found(entry, WebDav + "getetag").Value.Should().Be(created.Headers.ETag?.Tag);
        Missing(entry).Should().Equal(CalDav + "schedule-tag");
    }

    [Fact]
    public async Task Davx5_WhenItSyncsContacts_FindsTheAddressBookAndReadsANewCard()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;

        var principal = await FollowWellKnownAsync(client, "/.well-known/carddav", """<?xml version='1.0' encoding='UTF-8' ?><propfind xmlns="DAV:" xmlns:CARD="urn:ietf:params:xml:ns:carddav"><prop><resourcetype /><displayname /><CARD:addressbook-home-set /><current-user-principal /></prop></propfind>""");
        Found(principal, CardDav + "addressbook-home-set").Value.Should().Be("/dav-contacts/");

        using var home = await client.SendAsync(Propfind("/dav-contacts/", "1", """<?xml version='1.0' encoding='UTF-8' ?><propfind xmlns="DAV:" xmlns:CARD="urn:ietf:params:xml:ns:carddav"><prop><resourcetype /><displayname /><owner /><current-user-privilege-set /><CARD:addressbook-description /></prop></propfind>"""), Token);
        var book = Hrefs(await MultistatusAsync(home)).Single(href => !string.Equals(href, "/dav-contacts/", StringComparison.Ordinal));

        using var collection = await client.SendAsync(Propfind(book, "0", $"""<?xml version='1.0' encoding='UTF-8' ?><propfind xmlns="DAV:" xmlns:CARD="urn:ietf:params:xml:ns:carddav" xmlns:CS="{Server}"><prop><CARD:supported-address-data /><supported-report-set /><CS:getctag /><sync-token /></prop></propfind>"""), Token);
        var data = Found(ResponseOf(await MultistatusAsync(collection), book), CardDav + "supported-address-data");
        data.Elements(CardDav + "address-data-type").Select(type => type.Attribute("version")?.Value).Should().Equal("3.0", "4.0");

        var token = await SyncAsync(client, book, string.Empty, "<getetag />", expected: []);
        using var put = Put($"{book}ana-friend.vcf", Card("friend-1", "Friend"), create: true, mediaType: "text/vcard");
        (await client.SendAsync(put, Token)).StatusCode.Should().Be(HttpStatusCode.Created);
        await SyncAsync(client, book, token, "<getetag />", expected: [$"{book}ana-friend.vcf"]);

        using var read = await client.SendAsync(Report(book, $"""<?xml version='1.0' encoding='UTF-8' ?><CARD:addressbook-multiget xmlns="DAV:" xmlns:CARD="urn:ietf:params:xml:ns:carddav"><prop><getetag /><CARD:address-data /></prop><href>{book}ana-friend.vcf</href></CARD:addressbook-multiget>"""), Token);
        Found(ResponseOf(await MultistatusAsync(read), $"{book}ana-friend.vcf"), CardDav + "address-data").Value.Should().Contain("FN:Friend");
    }

    [Fact]
    public async Task Thunderbird_WhenItSubscribesAndQueriesEvents_ReadsThemWithMultiget()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;

        var principal = await FollowWellKnownAsync(client, "/.well-known/caldav",
            $"""<D:propfind xmlns:D="DAV:"><D:prop><D:resourcetype/><D:owner/><D:current-user-principal/><D:current-user-privilege-set/><D:supported-report-set/><C:supported-calendar-component-set xmlns:C="urn:ietf:params:xml:ns:caldav"/><CS:getctag xmlns:CS="{Server}"/></D:prop></D:propfind>""");
        Found(principal, WebDav + "current-user-principal").Value.Should().Be("/dav-principal/");

        using var homeSet = await client.SendAsync(Propfind("/dav-principal/", "0", """<D:propfind xmlns:D="DAV:" xmlns:C="urn:ietf:params:xml:ns:caldav"><D:prop><C:calendar-home-set/></D:prop></D:propfind>"""), Token);
        Found(ResponseOf(await MultistatusAsync(homeSet), "/dav-principal/"), CalDav + "calendar-home-set").Value.Should().Be("/dav-calendars/");

        using var home = await client.SendAsync(Propfind("/dav-calendars/", "1", $"""<D:propfind xmlns:D="DAV:" xmlns:C="urn:ietf:params:xml:ns:caldav" xmlns:A="{Ical}" xmlns:CS="{Server}"><D:prop><D:resourcetype/><D:displayname/><D:current-user-privilege-set/><A:calendar-color/><C:supported-calendar-component-set/><CS:getctag/></D:prop></D:propfind>"""), Token);
        var calendar = Hrefs(await MultistatusAsync(home)).Single(href => !string.Equals(href, "/dav-calendars/", StringComparison.Ordinal));

        using var created = await client.SendAsync(Put($"{calendar}tb-1.ics", Event("tb-1"), create: true), Token);
        created.StatusCode.Should().Be(HttpStatusCode.Created);

        using var query = await client.SendAsync(Report(calendar, """<C:calendar-query xmlns:D="DAV:" xmlns:C="urn:ietf:params:xml:ns:caldav"><D:prop><D:getetag/></D:prop><C:filter><C:comp-filter name="VCALENDAR"><C:comp-filter name="VEVENT"/></C:comp-filter></C:filter></C:calendar-query>"""), Token);
        var etags = await MultistatusAsync(query);
        Found(ResponseOf(etags, $"{calendar}tb-1.ics"), WebDav + "getetag").Value.Should().Be(created.Headers.ETag?.Tag);

        using var multiget = await client.SendAsync(Report(calendar, $"""<C:calendar-multiget xmlns:D="DAV:" xmlns:C="urn:ietf:params:xml:ns:caldav"><D:prop><D:getetag/><C:calendar-data/></D:prop><D:href>{calendar}tb-1.ics</D:href></C:calendar-multiget>"""), Token);
        Found(ResponseOf(await MultistatusAsync(multiget), $"{calendar}tb-1.ics"), CalDav + "calendar-data").Value.Should().Contain("UID:tb-1");

        using var changed = await client.SendAsync(Put($"{calendar}tb-1.ics", Event("tb-1", extra: "LOCATION:Office"), ifMatch: created.Headers.ETag?.Tag), Token);
        changed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var removed = await client.SendAsync(Delete($"{calendar}tb-1.ics", changed.Headers.ETag?.Tag), Token);
        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Apple_WhenTheCalendarAppSetsUpTheAccount_GetsThePrincipalTheHomeAndASync()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;

        var principal = await FollowWellKnownAsync(client, "/.well-known/caldav", """<?xml version="1.0" encoding="UTF-8"?><A:propfind xmlns:A="DAV:"><A:prop><A:current-user-principal/><A:principal-URL/><A:resourcetype/></A:prop></A:propfind>""");
        Found(principal, WebDav + "principal-URL").Value.Should().Be("/dav-principal/");

        using var options = await client.SendAsync(new HttpRequestMessage(HttpMethod.Options, "/dav-principal/"), Token);
        string.Join(',', options.Headers.GetValues("DAV")).Should().Contain("calendar-access");

        using var details = await client.SendAsync(Propfind("/dav-principal/", "0",
            $"""<?xml version="1.0" encoding="UTF-8"?><A:propfind xmlns:A="DAV:" xmlns:B="urn:ietf:params:xml:ns:caldav" xmlns:C="{Server}"><A:prop><B:calendar-home-set/><B:calendar-user-address-set/><A:current-user-principal/><A:displayname/><C:dropbox-home-URL/><C:email-address-set/><C:notification-URL/><A:principal-collection-set/><A:principal-URL/><A:resource-id/><B:schedule-inbox-URL/><B:schedule-outbox-URL/><A:supported-report-set/></A:prop></A:propfind>"""), Token);
        var detail = ResponseOf(await MultistatusAsync(details), "/dav-principal/");
        Found(detail, CalDav + "calendar-home-set").Value.Should().Be("/dav-calendars/");
        Missing(detail).Should().Contain(CalDav + "schedule-inbox-URL");

        using var home = await client.SendAsync(Propfind("/dav-calendars/", "1",
            $"""<?xml version="1.0" encoding="UTF-8"?><A:propfind xmlns:A="DAV:" xmlns:B="urn:ietf:params:xml:ns:caldav" xmlns:C="{Server}" xmlns:D="{Ical}"><A:prop><A:add-member/><C:allowed-sharing-modes/><D:autoprovisioned/><B:calendar-alarm/><D:calendar-color/><B:calendar-description/><B:calendar-free-busy-set/><D:calendar-order/><B:calendar-timezone/><A:current-user-privilege-set/><B:default-alarm-vevent-date/><B:default-alarm-vevent-datetime/><A:displayname/><C:getctag/><A:owner/><C:pre-publish-url/><C:publish-url/><C:push-transports/><C:pushkey/><A:quota-available-bytes/><A:quota-used-bytes/><D:refreshrate/><A:resource-id/><A:resourcetype/><B:schedule-calendar-transp/><B:schedule-default-calendar-URL/><C:source/><C:subscribed-strip-alarms/><C:subscribed-strip-attachments/><C:subscribed-strip-todos/><B:supported-calendar-component-set/><B:supported-calendar-component-sets/><A:supported-report-set/><A:sync-token/></A:prop></A:propfind>"""), Token);
        var homeDocument = await MultistatusAsync(home);
        var calendar = Hrefs(homeDocument).Single(href => !string.Equals(href, "/dav-calendars/", StringComparison.Ordinal));
        Found(ResponseOf(homeDocument, calendar), WebDav + "sync-token").Value.Should().NotBeEmpty();

        var token = await SyncAsync(client, calendar, string.Empty, "<A:getetag/><A:getcontenttype/>", expected: [], prefix: "A");
        (await client.SendAsync(Put($"{calendar}{Guid.NewGuid().ToString("D").ToUpperInvariant()}.ics", Event("apple-1"), create: true), Token)).StatusCode.Should().Be(HttpStatusCode.Created);
        var changes = await SyncAsync(client, calendar, token, "<A:getetag/><A:getcontenttype/>", expected: null, prefix: "A");
        changes.Should().NotBe(token);
    }

    [Fact]
    public async Task Apple_WhenTheContactsAppSetsUpTheAccount_ReadsTheAddressBookHome()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;

        var principal = await FollowWellKnownAsync(client, "/.well-known/carddav", """<?xml version="1.0" encoding="UTF-8"?><A:propfind xmlns:A="DAV:"><A:prop><A:current-user-principal/><A:principal-URL/><A:resourcetype/></A:prop></A:propfind>""");
        Found(principal, WebDav + "current-user-principal").Value.Should().Be("/dav-principal/");

        using var details = await client.SendAsync(Propfind("/dav-principal/", "0", """<?xml version="1.0" encoding="UTF-8"?><A:propfind xmlns:A="DAV:" xmlns:B="urn:ietf:params:xml:ns:carddav"><A:prop><B:addressbook-home-set/><A:displayname/><A:principal-URL/></A:prop></A:propfind>"""), Token);
        Found(ResponseOf(await MultistatusAsync(details), "/dav-principal/"), CardDav + "addressbook-home-set").Value.Should().Be("/dav-contacts/");

        using var home = await client.SendAsync(Propfind("/dav-contacts/", "1",
            $"""<?xml version="1.0" encoding="UTF-8"?><A:propfind xmlns:A="DAV:" xmlns:B="urn:ietf:params:xml:ns:carddav" xmlns:C="{Server}"><A:prop><A:current-user-privilege-set/><A:displayname/><C:getctag/><B:max-image-size/><B:max-resource-size/><C:me-card/><A:resource-id/><A:resourcetype/><A:supported-report-set/><A:sync-token/></A:prop></A:propfind>"""), Token);
        var document = await MultistatusAsync(home);
        var book = Hrefs(document).Single(href => !string.Equals(href, "/dav-contacts/", StringComparison.Ordinal));
        Found(ResponseOf(document, book), CardDav + "max-resource-size").Value.Should().Be("262144");

        using var put = Put($"{book}A1B2C3.vcf", Card("A1B2C3", "Apple Friend"), create: true, mediaType: "text/vcard");
        (await client.SendAsync(put, Token)).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    private static async Task<System.Xml.Linq.XElement> FollowWellKnownAsync(HttpClient client, string wellKnown, string body)
    {
        using var redirect = await client.SendAsync(Propfind(wellKnown, "0", body), Token);
        redirect.StatusCode.Should().Be(HttpStatusCode.MovedPermanently);
        var location = redirect.Headers.Location?.OriginalString ?? string.Empty;
        using var response = await client.SendAsync(Propfind(location, "0", body), Token);
        return ResponseOf(await MultistatusAsync(response), location);
    }

    private static async Task<string> SyncAsync(HttpClient client, string collection, string token, string properties, string[]? expected, string prefix = "")
    {
        var element = prefix.Length == 0 ? string.Empty : prefix + ":";
        var declaration = prefix.Length == 0 ? "xmlns=\"DAV:\"" : $"xmlns:{prefix}=\"DAV:\"";
        var tokenElement = token.Length == 0 ? $"<{element}sync-token/>" : $"<{element}sync-token>{token}</{element}sync-token>";
        var body = $"""<?xml version="1.0" encoding="UTF-8"?><{element}sync-collection {declaration}>{tokenElement}<{element}sync-level>1</{element}sync-level><{element}prop>{properties}</{element}prop></{element}sync-collection>""";
        using var response = await client.SendAsync(Report(collection, body, "0"), Token);
        var document = await MultistatusAsync(response);
        if (expected is not null)
        {
            Hrefs(document).Should().BeEquivalentTo(expected);
        }

        return document.Root?.Element(WebDav + "sync-token")?.Value ?? string.Empty;
    }
}
