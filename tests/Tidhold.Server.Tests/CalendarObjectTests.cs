using System.Net;
using System.Xml.Linq;
using AwesomeAssertions;
using static Tidhold.Server.Tests.PimTestClients;

namespace Tidhold.Server.Tests;

/// <summary>Writing, reading and deleting events, tasks and cards, with the checks every write goes through (ADR 0045).</summary>
public sealed class CalendarObjectTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Put_WithIfNoneMatchStar_CreatesTheEventThatGetReturnsWithTheSameTag()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        var text = Event("meeting-1");

        using var put = await client.SendAsync(Put($"{calendar}meeting-1.ics", text, create: true), Token);
        using var get = await client.GetAsync(new Uri($"{calendar}meeting-1.ics", UriKind.Relative), Token);

        put.StatusCode.Should().Be(HttpStatusCode.Created);
        put.Headers.ETag.Should().NotBeNull();
        get.StatusCode.Should().Be(HttpStatusCode.OK);
        get.Headers.ETag.Should().Be(put.Headers.ETag);
        (get.Content.Headers.ContentType?.MediaType ?? string.Empty).Should().Be("text/calendar");
        (await get.Content.ReadAsStringAsync(Token)).Should().Be(text);
    }

    [Fact]
    public async Task Put_WithIfNoneMatchStarOnAnExistingEvent_IsRefusedWith412()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        (await client.SendAsync(Put($"{calendar}a.ics", Event("a"), create: true), Token)).Dispose();

        using var again = await client.SendAsync(Put($"{calendar}a.ics", Event("a", extra: "LOCATION:Elsewhere"), create: true), Token);
        var stored = await client.GetStringAsync(new Uri($"{calendar}a.ics", UriKind.Relative), Token);

        again.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        stored.Should().NotContain("Elsewhere");
    }

    [Fact]
    public async Task Put_WithAStaleIfMatch_IsRefusedAndKeepsTheNewerText()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        using var created = await client.SendAsync(Put($"{calendar}a.ics", Event("a"), create: true), Token);
        var first = created.Headers.ETag?.Tag ?? string.Empty;
        using var phone = await client.SendAsync(Put($"{calendar}a.ics", Event("a", extra: "LOCATION:Phone"), ifMatch: first), Token);

        using var laptop = await client.SendAsync(Put($"{calendar}a.ics", Event("a", extra: "LOCATION:Laptop"), ifMatch: first), Token);
        var stored = await client.GetStringAsync(new Uri($"{calendar}a.ics", UriKind.Relative), Token);

        phone.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (phone.Headers.ETag?.Tag ?? string.Empty).Should().NotBe(first);
        laptop.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        stored.Should().Contain("LOCATION:Phone");
    }

    [Theory]
    [InlineData("not a calendar", "valid-calendar-data")]
    [InlineData("BEGIN:VCARD\r\nVERSION:3.0\r\nFN:Ana\r\nEND:VCARD\r\n", "valid-calendar-data")]
    [InlineData("BEGIN:VCALENDAR\r\nBEGIN:VJOURNAL\r\nUID:j\r\nEND:VJOURNAL\r\nEND:VCALENDAR\r\n", "supported-calendar-component")]
    public async Task Put_WhenTheTextIsNotAnEventOrATask_IsRefusedNamingThePrecondition(string text, string precondition)
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");

        using var response = await client.SendAsync(Put($"{calendar}bad.ics", text, create: true), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        XDocument.Parse(await response.Content.ReadAsStringAsync(Token)).Descendants(CalDav + precondition).Should().ContainSingle();
    }

    [Fact]
    public async Task Put_WhenTheBodyIsNotUtf8_IsRefused()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        using var request = new HttpRequestMessage(HttpMethod.Put, $"{calendar}bad.ics") { Content = new ByteArrayContent([.. System.Text.Encoding.UTF8.GetBytes(Event("a")), 0xFF, 0xFE]) };

        using var response = await client.SendAsync(request, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Put_WhenTheTextHoldsACharacterXmlCannotCarry_IsRefused()
    {
        using var test = await PimTestAccount.StartAsync();
        var calendar = await FirstCollectionAsync(test.Client, "/dav-calendars/");

        using var response = await test.Client.SendAsync(Put($"{calendar}bell.ics", Event("bell", extra: "DESCRIPTION:ring\u0007"), create: true), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Put_WhenAnotherObjectHasTheSameUid_IsRefusedWithNoUidConflict()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        (await client.SendAsync(Put($"{calendar}first.ics", Event("same"), create: true), Token)).Dispose();

        using var response = await client.SendAsync(Put($"{calendar}second.ics", Event("same"), create: true), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        XDocument.Parse(await response.Content.ReadAsStringAsync(Token)).Descendants(CalDav + "no-uid-conflict").Should().ContainSingle();
    }

    [Fact]
    public async Task Put_WhenTheObjectIsLargerThanTheLimit_IsRefusedWith413()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumObjectBytes", "1024"));
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");

        using var response = await client.SendAsync(Put($"{calendar}big.ics", Event("big", extra: "DESCRIPTION:" + new string('x', 2000)), create: true), Token);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task Put_WhenTheCalendarHoldsTheMostObjects_IsRefusedWith507()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumObjectsPerCollection", "1"));
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        (await client.SendAsync(Put($"{calendar}a.ics", Event("a"), create: true), Token)).Dispose();

        using var second = await client.SendAsync(Put($"{calendar}b.ics", Event("b"), create: true), Token);
        using var replace = await client.SendAsync(Put($"{calendar}a.ics", Event("a", extra: "LOCATION:Here")), Token);

        second.StatusCode.Should().Be(HttpStatusCode.InsufficientStorage);
        replace.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData("a%5Cb.ics")]
    [InlineData("a%2Fb.ics")]
    [InlineData("%2E%2E")]
    [InlineData("a%01b.ics")]
    public async Task Put_WhenTheNameIsNotAPlainName_IsRefused(string name)
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");

        using var request = Put(new Uri($"http://localhost{calendar}{name}").ToString(), Event("odd"), create: true);
        using var response = await client.SendAsync(request, Token);

        ((int)response.StatusCode).Should().BeOneOf(400, 404, 405);
    }

    [Fact]
    public async Task Delete_WithAStaleIfMatchThenTheCurrentOne_RemovesTheEventOnlyTheSecondTime()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        using var created = await client.SendAsync(Put($"{calendar}a.ics", Event("a"), create: true), Token);
        using var changed = await client.SendAsync(Put($"{calendar}a.ics", Event("a", extra: "LOCATION:Here")), Token);

        using var stale = await client.SendAsync(Delete($"{calendar}a.ics", created.Headers.ETag?.Tag), Token);
        using var current = await client.SendAsync(Delete($"{calendar}a.ics", changed.Headers.ETag?.Tag), Token);
        using var get = await client.GetAsync(new Uri($"{calendar}a.ics", UriKind.Relative), Token);

        stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        current.StatusCode.Should().Be(HttpStatusCode.NoContent);
        get.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Put_InACalendarOfAnotherAccount_IsNotFound()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        using var bob = await ShareTestSession.SignInAsync(test.Factory, "bob");
        using var bobClient = await CalendarDeviceAsync(test.Factory, bob, "bob");
        var bobCalendar = await FirstCollectionAsync(bobClient, "/dav-calendars/");
        (await bobClient.SendAsync(Put($"{bobCalendar}secret.ics", Event("secret"), create: true), Token)).Dispose();

        using var put = await client.SendAsync(Put($"{bobCalendar}intruder.ics", Event("intruder"), create: true), Token);
        using var get = await client.GetAsync(new Uri($"{bobCalendar}secret.ics", UriKind.Relative), Token);
        using var propfind = await client.SendAsync(Propfind(bobCalendar, "1"), Token);

        put.StatusCode.Should().Be(HttpStatusCode.NotFound);
        get.StatusCode.Should().Be(HttpStatusCode.NotFound);
        propfind.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Put_ACardInTheAddressBook_IsReadBackAsAVCard()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var book = await FirstCollectionAsync(client, "/dav-contacts/");

        using var put = await client.SendAsync(Put($"{book}bob.vcf", Card("bob-1", "Bob Martin"), create: true, mediaType: "text/vcard"), Token);
        using var get = await client.GetAsync(new Uri($"{book}bob.vcf", UriKind.Relative), Token);
        using var wrong = await client.SendAsync(Put($"{book}event.vcf", Event("e"), create: true, mediaType: "text/vcard"), Token);

        put.StatusCode.Should().Be(HttpStatusCode.Created);
        (get.Content.Headers.ContentType?.MediaType ?? string.Empty).Should().Be("text/vcard");
        wrong.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Propfind_OnACalendarAfterAPut_ListsTheEventWithItsTagAndChangesTheCollectionTag()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        const string tags = "<d:propfind xmlns:d=\"DAV:\" xmlns:cs=\"http://calendarserver.org/ns/\"><d:prop><cs:getctag/><d:sync-token/><d:getetag/></d:prop></d:propfind>";
        using var before = await client.SendAsync(Propfind(calendar, "0", tags), Token);
        var ctagBefore = Found(ResponseOf(await MultistatusAsync(before), calendar), CalendarServer + "getctag").Value;
        using var put = await client.SendAsync(Put($"{calendar}a.ics", Event("a"), create: true), Token);

        using var after = await client.SendAsync(Propfind(calendar, "1", tags), Token);
        var document = await MultistatusAsync(after);

        Found(ResponseOf(document, calendar), CalendarServer + "getctag").Value.Should().NotBe(ctagBefore);
        Found(ResponseOf(document, $"{calendar}a.ics"), WebDav + "getetag").Value.Should().Be(put.Headers.ETag?.Tag);
    }
}
