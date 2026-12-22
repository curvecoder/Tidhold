using System.Net;
using System.Xml.Linq;
using AwesomeAssertions;
using static Tidhold.Server.Tests.PimTestClients;

namespace Tidhold.Server.Tests;

/// <summary>The REPORT requests of CalDAV, CardDAV and WebDAV sync that clients use to read collections (ADR 0045).</summary>
public sealed class CalendarReportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CalendarQuery_WithATimeRange_ReturnsTheEventsThatMayOverlapItAndTheRepeatingOnes()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        await PutAsync(client, $"{calendar}inside.ics", Event("inside", "20261222T100000Z", "20261222T110000Z"));
        await PutAsync(client, $"{calendar}before.ics", Event("before", "20261101T100000Z", "20261101T110000Z"));
        await PutAsync(client, $"{calendar}weekly.ics", Event("weekly", "20260105T090000Z", "20260105T100000Z", "RRULE:FREQ=WEEKLY"));
        await PutAsync(client, $"{calendar}later.ics", Event("later", "20270301T090000Z", "20270301T100000Z", "RRULE:FREQ=WEEKLY"));
        await PutAsync(client, $"{calendar}task.ics", PimTestClients.Task("task"));
        const string query =
            """
            <c:calendar-query xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav">
              <d:prop><d:getetag/><c:calendar-data/></d:prop>
              <c:filter><c:comp-filter name="VCALENDAR"><c:comp-filter name="VEVENT"><c:time-range start="20261201T000000Z" end="20270101T000000Z"/></c:comp-filter></c:comp-filter></c:filter>
            </c:calendar-query>
            """;

        using var response = await client.SendAsync(Report(calendar, query), Token);
        var document = await MultistatusAsync(response);

        Hrefs(document).Should().BeEquivalentTo($"{calendar}inside.ics", $"{calendar}weekly.ics");
        Found(ResponseOf(document, $"{calendar}inside.ics"), CalDav + "calendar-data").Value.Should().Contain("UID:inside");
    }

    [Fact]
    public async Task CalendarQuery_ForTasksWithoutRange_ReturnsOnlyTheTasks()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        await PutAsync(client, $"{calendar}event.ics", Event("event"));
        await PutAsync(client, $"{calendar}task.ics", PimTestClients.Task("task"));
        const string query =
            """
            <c:calendar-query xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav">
              <d:prop><d:getetag/></d:prop>
              <c:filter><c:comp-filter name="VCALENDAR"><c:comp-filter name="VTODO"/></c:comp-filter></c:filter>
            </c:calendar-query>
            """;

        using var response = await client.SendAsync(Report(calendar, query), Token);

        Hrefs(await MultistatusAsync(response)).Should().Equal($"{calendar}task.ics");
    }

    [Fact]
    public async Task CalendarMultiget_WhenOneHrefIsMissing_ReturnsTheOthersAndNotFoundForIt()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        await PutAsync(client, $"{calendar}a.ics", Event("a"));
        await PutAsync(client, $"{calendar}b.ics", Event("b"));
        var multiget =
            $"""
            <c:calendar-multiget xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav">
              <d:prop><d:getetag/><c:calendar-data/></d:prop>
              <d:href>{calendar}a.ics</d:href>
              <d:href>http://localhost{calendar}b.ics</d:href>
              <d:href>{calendar}missing.ics</d:href>
            </c:calendar-multiget>
            """;

        using var response = await client.SendAsync(Report(calendar, multiget), Token);
        var document = await MultistatusAsync(response);

        Found(ResponseOf(document, $"{calendar}a.ics"), CalDav + "calendar-data").Value.Should().Contain("UID:a");
        Found(ResponseOf(document, $"{calendar}b.ics"), CalDav + "calendar-data").Value.Should().Contain("UID:b");
        (ResponseOf(document, $"{calendar}missing.ics").Element(WebDav + "status")?.Value ?? string.Empty).Should().Contain("404");
    }

    [Fact]
    public async Task SyncCollection_WithTheTokenOfAnEarlierSync_ReturnsTheChangedAndTheRemovedObjectsOnly()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        await PutAsync(client, $"{calendar}kept.ics", Event("kept"));
        await PutAsync(client, $"{calendar}removed.ics", Event("removed"));
        using var initial = await client.SendAsync(Report(calendar, Sync(string.Empty), "0"), Token);
        var first = await MultistatusAsync(initial);
        var token = first.Root?.Element(WebDav + "sync-token")?.Value ?? string.Empty;
        await PutAsync(client, $"{calendar}added.ics", Event("added"));
        (await client.SendAsync(Delete($"{calendar}removed.ics"), Token)).Dispose();

        using var delta = await client.SendAsync(Report(calendar, Sync(token), "0"), Token);
        var second = await MultistatusAsync(delta);

        Hrefs(first).Should().BeEquivalentTo($"{calendar}kept.ics", $"{calendar}removed.ics");
        token.Should().NotBeEmpty();
        Hrefs(second).Should().BeEquivalentTo($"{calendar}added.ics", $"{calendar}removed.ics");
        Found(ResponseOf(second, $"{calendar}added.ics"), WebDav + "getetag").Value.Should().NotBeEmpty();
        (ResponseOf(second, $"{calendar}removed.ics").Element(WebDav + "status")?.Value ?? string.Empty).Should().Contain("404");
        (second.Root?.Element(WebDav + "sync-token")?.Value ?? string.Empty).Should().NotBe(token);
    }

    [Fact]
    public async Task SyncCollection_WithATokenOfAnotherCollection_IsRefusedAsNotValid()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        var book = await FirstCollectionAsync(client, "/dav-contacts/");
        using var initial = await client.SendAsync(Report(book, Sync(string.Empty), "0"), Token);
        var token = (await MultistatusAsync(initial)).Root?.Element(WebDav + "sync-token")?.Value ?? string.Empty;

        using var response = await client.SendAsync(Report(calendar, Sync(token), "0"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        XDocument.Parse(await response.Content.ReadAsStringAsync(Token)).Descendants(WebDav + "valid-sync-token").Should().ContainSingle();
    }

    [Fact]
    public async Task SyncCollection_WhenTheRemovalsSinceTheTokenWereDropped_IsRefusedAsNotValid()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:ChangeRetentionDays", "0"));
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        await PutAsync(client, $"{calendar}a.ics", Event("a"));
        await PutAsync(client, $"{calendar}b.ics", Event("b"));
        using var initial = await client.SendAsync(Report(calendar, Sync(string.Empty), "0"), Token);
        var token = (await MultistatusAsync(initial)).Root?.Element(WebDav + "sync-token")?.Value ?? string.Empty;
        (await client.SendAsync(Delete($"{calendar}a.ics"), Token)).Dispose();
        (await client.SendAsync(Delete($"{calendar}b.ics"), Token)).Dispose();

        using var response = await client.SendAsync(Report(calendar, Sync(token), "0"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AddressbookMultiget_WhenCardsAreAsked_ReturnsTheirData()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var book = await FirstCollectionAsync(client, "/dav-contacts/");
        await PutAsync(client, $"{book}bob.vcf", Card("bob", "Bob Martin"));
        var multiget =
            $"""
            <c:addressbook-multiget xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:carddav">
              <d:prop><d:getetag/><c:address-data/></d:prop>
              <d:href>{book}bob.vcf</d:href>
            </c:addressbook-multiget>
            """;

        using var response = await client.SendAsync(Report(book, multiget), Token);

        Found(ResponseOf(await MultistatusAsync(response), $"{book}bob.vcf"), CardDav + "address-data").Value.Should().Contain("FN:Bob Martin");
    }

    [Theory]
    [InlineData("contains", "mart", "anyof", false, "bob.vcf")]
    [InlineData("equals", "carla diaz", "anyof", false, "carla.vcf")]
    [InlineData("starts-with", "Bob", "anyof", true, "carla.vcf")]
    public async Task AddressbookQuery_WithATextMatch_ReturnsTheMatchingCards(string match, string text, string test, bool negate, string expected)
    {
        using var account = await PimTestAccount.StartAsync();
        var client = account.Client;
        var book = await FirstCollectionAsync(client, "/dav-contacts/");
        await PutAsync(client, $"{book}bob.vcf", Card("bob", "Bob Martin"));
        await PutAsync(client, $"{book}carla.vcf", Card("carla", "Carla Diaz"));
        var query =
            $"""
            <c:addressbook-query xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:carddav">
              <d:prop><d:getetag/></d:prop>
              <c:filter test="{test}"><c:prop-filter name="FN"><c:text-match collation="i;unicode-casemap" match-type="{match}" negate-condition="{(negate ? "yes" : "no")}">{text}</c:text-match></c:prop-filter></c:filter>
            </c:addressbook-query>
            """;

        using var response = await client.SendAsync(Report(book, query), Token);

        Hrefs(await MultistatusAsync(response)).Should().Equal($"{book}{expected}");
    }

    [Fact]
    public async Task Report_WhenTheBodyDeclaresADocumentType_IsRefusedWithoutReadingTheEntity()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        var secret = Path.Combine(test.Factory.DataDirectory, "secret.txt");
        await File.WriteAllTextAsync(secret, "do not read", Token);
        var body =
            $"""
            <?xml version="1.0"?>
            <!DOCTYPE d [<!ENTITY x SYSTEM "file:///{secret.Replace('\\', '/')}">]>
            <c:calendar-multiget xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav"><d:prop><d:getetag/></d:prop><d:href>&x;</d:href></c:calendar-multiget>
            """;

        using var response = await client.SendAsync(Report(calendar, body), Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Token)).Should().NotContain("do not read");
    }

    [Fact]
    public async Task Report_WhenTheBodyIsLargerThanTheLimit_IsRefusedWith413()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumRequestBytes", "1024"));
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        var hrefs = string.Concat(Enumerable.Range(0, 100).Select(index => $"<d:href>{calendar}{index}.ics</d:href>"));
        var body = $"<c:calendar-multiget xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:caldav\"><d:prop><d:getetag/></d:prop>{hrefs}</c:calendar-multiget>";

        using var response = await client.SendAsync(Report(calendar, body), Token);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task CalendarMultiget_WhenItAsksForMoreHrefsThanTheLimit_IsRefused()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumMultigetHrefs", "2"));
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        var hrefs = string.Concat(Enumerable.Range(0, 3).Select(index => $"<d:href>{calendar}{index}.ics</d:href>"));
        var body = $"<c:calendar-multiget xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:caldav\"><d:prop><d:getetag/></d:prop>{hrefs}</c:calendar-multiget>";

        using var response = await client.SendAsync(Report(calendar, body), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private static string Sync(string token) =>
        $"""
        <?xml version="1.0" encoding="utf-8" ?>
        <d:sync-collection xmlns:d="DAV:"><d:sync-token>{token}</d:sync-token><d:sync-level>1</d:sync-level><d:prop><d:getetag/></d:prop></d:sync-collection>
        """;

    private static async Task PutAsync(HttpClient client, string path, string text)
    {
        using var response = await client.SendAsync(Put(path, text, create: true, mediaType: path.EndsWith(".vcf", StringComparison.Ordinal) ? "text/vcard" : "text/calendar"), Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }
}
