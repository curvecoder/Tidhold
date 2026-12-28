using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using static Tidhold.Server.Tests.PimTestClients;

namespace Tidhold.Server.Tests;

/// <summary>Importing <c>.ics</c> and <c>.vcf</c> files into a calendar or an address book from the interface.</summary>
public sealed class CalendarImportTests
{
    private const string Collections = "/api/collections";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Import_WhenTheFileIsAGoogleContactsExport_StoresEachCard()
    {
        using var test = await PimTestAccount.StartAsync();
        var book = await OwnedAsync(test.Session, "addressbook");

        using var response = await ImportAsync(test.Session, book.Id, await File.ReadAllBytesAsync(PimFileSplitterTests.FixturePath("google-contacts.vcf"), Token));
        var report = await ReportOf(response);
        using var listing = await test.Client.SendAsync(Propfind(book.Href, "1"), Token);

        report.GetProperty("imported").GetInt32().Should().Be(3);
        report.GetProperty("updated").GetInt32().Should().Be(0);
        report.GetProperty("refusedCount").GetInt32().Should().Be(0);
        Hrefs(await MultistatusAsync(listing)).Should().HaveCount(4);
    }

    [Fact]
    public async Task Import_WhenTheFileIsAGoogleCalendarExport_StoresEachEventWithItsTimeZone()
    {
        using var test = await PimTestAccount.StartAsync();
        var calendar = await OwnedAsync(test.Session, "calendar");
        const string query =
            """
            <c:calendar-query xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav">
              <d:prop><c:calendar-data/></d:prop>
              <c:filter><c:comp-filter name="VCALENDAR"><c:comp-filter name="VEVENT"><c:time-range start="20261201T000000Z" end="20270101T000000Z"/></c:comp-filter></c:comp-filter></c:filter>
            </c:calendar-query>
            """;

        using var response = await ImportAsync(test.Session, calendar.Id, await File.ReadAllBytesAsync(PimFileSplitterTests.FixturePath("google-calendar.ics"), Token));
        var report = await ReportOf(response);
        using var found = await test.Client.SendAsync(Report(calendar.Href, query), Token);
        var data = (await MultistatusAsync(found)).Descendants(CalDav + "calendar-data").Select(element => element.Value).ToList();

        report.GetProperty("imported").GetInt32().Should().Be(2);
        data.Should().HaveCount(2);
        data.Should().ContainSingle(text => text.Contains("RRULE:FREQ=WEEKLY", StringComparison.Ordinal))
            .Which.Should().Contain("BEGIN:VTIMEZONE").And.Contain("RECURRENCE-ID;TZID=Europe/Paris:20261014T180000");
    }

    [Fact]
    public async Task Import_WhenAnEventHoldsACharacterXmlCannotCarry_StoresItWithoutThatCharacter()
    {
        using var test = await PimTestAccount.StartAsync();
        var calendar = await OwnedAsync(test.Session, "calendar");

        using var response = await ImportAsync(test.Session, calendar.Id, Encoding.UTF8.GetBytes(Event("bell", extra: "DESCRIPTION:ring\u0007")));
        var report = await ReportOf(response);
        using var listing = await test.Client.SendAsync(Propfind(calendar.Href, "1"), Token);
        var href = Hrefs(await MultistatusAsync(listing))[^1];

        report.GetProperty("imported").GetInt32().Should().Be(1);
        (await test.Client.GetStringAsync(new Uri(href, UriKind.Relative), Token)).Should().Contain("DESCRIPTION:ring\r\n");
    }

    [Fact]
    public async Task Import_WhenAUidIsAlreadyInTheCollection_ReplacesTheObjectAndCountsItAsUpdated()
    {
        using var test = await PimTestAccount.StartAsync();
        var calendar = await OwnedAsync(test.Session, "calendar");
        (await test.Client.SendAsync(Put($"{calendar.Href}meeting.ics", Event("meeting"), create: true), Token)).Dispose();

        using var response = await ImportAsync(test.Session, calendar.Id, Encoding.UTF8.GetBytes(Event("meeting", extra: "LOCATION:Room 2") + Event("lunch")));
        var report = await ReportOf(response);
        using var get = await test.Client.GetAsync($"{calendar.Href}meeting.ics", Token);

        report.GetProperty("imported").GetInt32().Should().Be(1);
        report.GetProperty("updated").GetInt32().Should().Be(1);
        (await get.Content.ReadAsStringAsync(Token)).Should().Contain("LOCATION:Room 2");
    }

    [Fact]
    public async Task Import_WhenAGoogleContactsExportIsImportedTwice_StoresEachCardOnceAndCountsThemAsUnchanged()
    {
        using var test = await PimTestAccount.StartAsync();
        var book = await OwnedAsync(test.Session, "addressbook");
        var file = await File.ReadAllBytesAsync(PimFileSplitterTests.FixturePath("google-contacts.vcf"), Token);
        (await ImportAsync(test.Session, book.Id, file)).Dispose();
        var token = await SyncTokenAsync(test.Client, book.Href, string.Empty);

        using var again = await ImportAsync(test.Session, book.Id, file);
        var report = await ReportOf(again);
        using var listing = await test.Client.SendAsync(Propfind(book.Href, "1"), Token);

        report.GetProperty("imported").GetInt32().Should().Be(0);
        report.GetProperty("updated").GetInt32().Should().Be(0);
        report.GetProperty("unchanged").GetInt32().Should().Be(3);
        Hrefs(await MultistatusAsync(listing)).Should().HaveCount(4);
        (await SyncTokenAsync(test.Client, book.Href, string.Empty)).Should().Be(token);
    }

    [Fact]
    public async Task Import_WhenAGoogleCalendarExportIsImportedTwice_CountsEveryEventAsUnchanged()
    {
        using var test = await PimTestAccount.StartAsync();
        var calendar = await OwnedAsync(test.Session, "calendar");
        var file = await File.ReadAllBytesAsync(PimFileSplitterTests.FixturePath("google-calendar.ics"), Token);
        (await ImportAsync(test.Session, calendar.Id, file)).Dispose();

        using var again = await ImportAsync(test.Session, calendar.Id, file);
        var report = await ReportOf(again);

        report.GetProperty("imported").GetInt32().Should().Be(0);
        report.GetProperty("updated").GetInt32().Should().Be(0);
        report.GetProperty("unchanged").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task Import_WhenTheFileHoldsOneChangedDateOfAStoredSeries_KeepsTheSeriesAndSaysSo()
    {
        using var test = await PimTestAccount.StartAsync();
        var calendar = await OwnedAsync(test.Session, "calendar");
        (await ImportAsync(test.Session, calendar.Id, Encoding.UTF8.GetBytes(Event("weekly", extra: "RRULE:FREQ=WEEKLY")))).Dispose();

        using var response = await ImportAsync(test.Session, calendar.Id, Encoding.UTF8.GetBytes(Event("weekly", "20261229T140000Z", "20261229T150000Z", "RECURRENCE-ID:20261229T100000Z")));
        var report = await ReportOf(response);
        using var listing = await test.Client.SendAsync(Propfind(calendar.Href, "1"), Token);
        var stored = await test.Client.GetStringAsync(new Uri(Hrefs(await MultistatusAsync(listing))[^1], UriKind.Relative), Token);

        stored.Should().Contain("RRULE:FREQ=WEEKLY");
        report.GetProperty("updated").GetInt32().Should().Be(0);
        report.GetProperty("notImported").GetInt32().Should().Be(0);
        report.GetProperty("refused").EnumerateArray().Single().GetProperty("reason").GetString().Should().Be("occurrence-only");
    }

    [Fact]
    public async Task Import_WhenACardWithoutUidWasEditedSinceTheLastImport_AddsTheEditedCardBesideTheOldOne()
    {
        using var test = await PimTestAccount.StartAsync();
        var book = await OwnedAsync(test.Session, "addressbook");
        const string card = "BEGIN:VCARD\r\nVERSION:3.0\r\nFN:Ana\r\nN:;Ana;;;\r\nEND:VCARD\r\n";
        (await ImportAsync(test.Session, book.Id, Encoding.UTF8.GetBytes(card))).Dispose();

        using var again = await ImportAsync(test.Session, book.Id, Encoding.UTF8.GetBytes(card.Replace("END:VCARD", "TEL:+33 6 00 00 00 09\r\nEND:VCARD", StringComparison.Ordinal)));
        var report = await ReportOf(again);

        report.GetProperty("imported").GetInt32().Should().Be(1);
        report.GetProperty("unchanged").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task Import_WhenOneObjectIsNotValid_RefusesItWithItsReasonAndStoresTheOthers()
    {
        using var test = await PimTestAccount.StartAsync();
        var book = await OwnedAsync(test.Session, "addressbook");
        var file = Card("urn:uuid:1", "Ana") + "BEGIN:VCARD\r\nVERSION:2.1\r\nFN:Old card\r\nEND:VCARD\r\n" + Card("urn:uuid:2", "Bob");

        using var response = await ImportAsync(test.Session, book.Id, Encoding.UTF8.GetBytes(file));
        var report = await ReportOf(response);

        report.GetProperty("imported").GetInt32().Should().Be(2);
        report.GetProperty("refusedCount").GetInt32().Should().Be(1);
        var refused = report.GetProperty("refused").EnumerateArray().Single();
        refused.GetProperty("label").GetString().Should().Be("Old card");
        refused.GetProperty("reason").GetString().Should().Be("unsupported-version");
    }

    [Fact]
    public async Task Import_WhenMoreThanTwentyObjectsAreRefused_ListsTheFirstTwentyAndCountsThemAll()
    {
        using var test = await PimTestAccount.StartAsync();
        var book = await OwnedAsync(test.Session, "addressbook");
        var file = string.Concat(Enumerable.Range(1, 25).Select(index => $"BEGIN:VCARD\r\nVERSION:4.0\r\nUID:urn:uuid:{index}\r\nN:Nameless;;;;\r\nEND:VCARD\r\n"));

        using var response = await ImportAsync(test.Session, book.Id, Encoding.UTF8.GetBytes(file));
        var report = await ReportOf(response);

        report.GetProperty("refusedCount").GetInt32().Should().Be(25);
        report.GetProperty("refused").GetArrayLength().Should().Be(20);
        report.GetProperty("refused")[0].GetProperty("reason").GetString().Should().Be("not-valid");
    }

    [Fact]
    public async Task Import_WhenAnObjectIsLargerThanTheObjectLimit_RefusesItAsTooLarge()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumObjectBytes", "1024"));
        var book = await OwnedAsync(test.Session, "addressbook");
        var file = Card("urn:uuid:1", "Ana") + Card("urn:uuid:2", "Photo", "photo@example.org").Replace("END:VCARD", "PHOTO:data:image/jpeg;base64," + new string('A', 2000) + "\r\nEND:VCARD", StringComparison.Ordinal);

        using var response = await ImportAsync(test.Session, book.Id, Encoding.UTF8.GetBytes(file));
        var report = await ReportOf(response);

        report.GetProperty("imported").GetInt32().Should().Be(1);
        report.GetProperty("refused")[0].GetProperty("reason").GetString().Should().Be("too-large");
    }

    [Fact]
    public async Task Import_WhenTheFileIsLargerThanTheImportLimit_IsRefusedWith413AndStoresNothing()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumImportBytes", "2048"));
        var book = await OwnedAsync(test.Session, "addressbook");
        var file = string.Concat(Enumerable.Range(1, 40).Select(index => Card($"urn:uuid:{index}", $"Person {index}")));

        using var response = await ImportAsync(test.Session, book.Id, Encoding.UTF8.GetBytes(file), chunked: true);
        using var listing = await test.Client.SendAsync(Propfind(book.Href, "1"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        Hrefs(await MultistatusAsync(listing)).Should().HaveCount(1);
    }

    [Fact]
    public async Task Import_WhenTheFileHoldsMoreObjectsThanTheImportLimit_IsRefusedWith413AndStoresNothing()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumImportObjects", "2"));
        var book = await OwnedAsync(test.Session, "addressbook");

        using var response = await ImportAsync(test.Session, book.Id, await File.ReadAllBytesAsync(PimFileSplitterTests.FixturePath("google-contacts.vcf"), Token));
        using var listing = await test.Client.SendAsync(Propfind(book.Href, "1"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        Hrefs(await MultistatusAsync(listing)).Should().HaveCount(1);
    }

    [Fact]
    public async Task Import_WhenTheEventsTakeTooMuchRoomTogether_IsRefusedWith413AndStoresNothing()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumImportTextBytes", "1024"));
        var calendar = await OwnedAsync(test.Session, "calendar");

        using var response = await ImportAsync(test.Session, calendar.Id, await File.ReadAllBytesAsync(PimFileSplitterTests.FixturePath("google-calendar.ics"), Token));
        using var listing = await test.Client.SendAsync(Propfind(calendar.Href, "1"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        (await response.Content.ReadAsStringAsync(Token)).Should().Contain("Split it into smaller files");
        Hrefs(await MultistatusAsync(listing)).Should().HaveCount(1);
    }

    [Fact]
    public async Task Import_WhenTheCollectionFillsUp_StopsAndCountsWhatWasNotImported()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumObjectsPerCollection", "2"));
        var book = await OwnedAsync(test.Session, "addressbook");

        using var response = await ImportAsync(test.Session, book.Id, await File.ReadAllBytesAsync(PimFileSplitterTests.FixturePath("google-contacts.vcf"), Token));
        var report = await ReportOf(response);

        report.GetProperty("imported").GetInt32().Should().Be(2);
        report.GetProperty("stopped").GetString().Should().Be("collection-full");
        report.GetProperty("notImported").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task Import_WhenTheStorageIsFull_StopsBeforeTheObjectThatDoesNotFit()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Quotas:DefaultBytes", "250"));
        var book = await OwnedAsync(test.Session, "addressbook");
        var file = Card("urn:uuid:1", "Ana") + Card("urn:uuid:2", "Bob") + Card("urn:uuid:3", "Chloé");

        using var response = await ImportAsync(test.Session, book.Id, Encoding.UTF8.GetBytes(file));
        var report = await ReportOf(response);
        using var listing = await test.Client.SendAsync(Propfind(book.Href, "1"), Token);

        report.GetProperty("stopped").GetString().Should().Be("quota");
        var imported = report.GetProperty("imported").GetInt32();
        imported.Should().BeInRange(1, 2);
        report.GetProperty("notImported").GetInt32().Should().Be(3 - imported);
        Hrefs(await MultistatusAsync(listing)).Should().HaveCount(1 + imported);
    }

    [Fact]
    public async Task Import_WhenDone_GivesClientsEveryObjectFromTheirLastToken()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumSyncResults", "2"));
        var book = await OwnedAsync(test.Session, "addressbook");
        var token = await SyncTokenAsync(test.Client, book.Href, string.Empty);

        (await ImportAsync(test.Session, book.Id, await File.ReadAllBytesAsync(PimFileSplitterTests.FixturePath("google-contacts.vcf"), Token))).Dispose();
        var names = new List<string>();
        for (var page = 0; page < 5; page++)
        {
            using var sync = await test.Client.SendAsync(Report(book.Href, SyncBody(token)), Token);
            var document = await MultistatusAsync(sync);
            names.AddRange(Hrefs(document).Where(href => href.EndsWith(".vcf", StringComparison.Ordinal)));
            token = document.Root?.Element(WebDav + "sync-token")?.Value ?? string.Empty;
        }

        names.Distinct(StringComparer.Ordinal).Should().HaveCount(3);
    }

    [Fact]
    public async Task Import_WhenTheCallerCanOnlyReadTheCollection_IsRefusedWith403()
    {
        using var test = await PimTestAccount.StartAsync();
        var calendar = await OwnedAsync(test.Session, "calendar");
        var (bob, bobClient) = await test.AddAccountAsync("bob");
        using (bobClient)
        using (bob)
        {
            (await test.Session.Api.PutAsync($"{Collections}/{calendar.Id}/grants", new { kind = "user", id = bob.UserId, right = "read" }, Token)).Dispose();

            using var response = await ImportAsync(bob, calendar.Id, Encoding.UTF8.GetBytes(Event("intruder")));

            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task Import_WhenTheCallerCanWriteASharedCollection_StoresTheObjects()
    {
        using var test = await PimTestAccount.StartAsync();
        var calendar = await OwnedAsync(test.Session, "calendar");
        var (bob, bobClient) = await test.AddAccountAsync("bob");
        using (bobClient)
        using (bob)
        {
            (await test.Session.Api.PutAsync($"{Collections}/{calendar.Id}/grants", new { kind = "user", id = bob.UserId, right = "write" }, Token)).Dispose();

            using var response = await ImportAsync(bob, calendar.Id, Encoding.UTF8.GetBytes(Event("from-bob")));

            (await ReportOf(response)).GetProperty("imported").GetInt32().Should().Be(1);
        }
    }

    [Fact]
    public async Task Import_WhenTheCollectionIsNotSharedWithTheCaller_IsNotFound()
    {
        using var test = await PimTestAccount.StartAsync();
        var calendar = await OwnedAsync(test.Session, "calendar");
        var (bob, bobClient) = await test.AddAccountAsync("bob");
        using (bobClient)
        using (bob)
        {
            using var response = await ImportAsync(bob, calendar.Id, Encoding.UTF8.GetBytes(Event("intruder")));

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
    }

    [Fact]
    public async Task Import_WithoutTheAntiforgeryToken_IsRefused()
    {
        using var test = await PimTestAccount.StartAsync();
        var calendar = await OwnedAsync(test.Session, "calendar");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Collections}/{calendar.Id}/import") { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(Event("forged"))) };

        using var response = await test.Session.Api.Client.SendAsync(request, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Token)).Should().Contain("anti-forgery");
    }

    [Fact]
    public async Task Import_WhenTheFileIsNotUtf8_IsRefusedWith400()
    {
        using var test = await PimTestAccount.StartAsync();
        var book = await OwnedAsync(test.Session, "addressbook");
        byte[] latin1 = [.. Encoding.ASCII.GetBytes("BEGIN:VCARD\r\nVERSION:3.0\r\nFN:Chlo"), 0xE9, .. Encoding.ASCII.GetBytes("\r\nEND:VCARD\r\n")];

        using var response = await ImportAsync(test.Session, book.Id, latin1);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Import_WhenTheFileHoldsNoObjectOfTheCollectionsKind_IsRefusedWith400()
    {
        using var test = await PimTestAccount.StartAsync();
        var calendar = await OwnedAsync(test.Session, "calendar");

        using var response = await ImportAsync(test.Session, calendar.Id, Encoding.UTF8.GetBytes(Card("urn:uuid:1", "Ana")));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static async Task<(Guid Id, string Href)> OwnedAsync(ShareTestSession session, string kind)
    {
        var collection = (await session.GetJsonAsync(Collections)).GetProperty("owned").EnumerateArray()
            .First(entry => string.Equals(entry.GetProperty("kind").GetString(), kind, StringComparison.Ordinal));
        return (collection.GetProperty("id").GetGuid(), collection.GetProperty("href").GetString() ?? string.Empty);
    }

    private static Task<HttpResponseMessage> ImportAsync(ShareTestSession session, Guid id, byte[] file, bool chunked = false)
    {
        HttpContent content = chunked ? new StreamContent(new MemoryStream(file)) : new ByteArrayContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return session.Api.SendContentAsync(HttpMethod.Post, $"{Collections}/{id}/import", content, Token);
    }

    private static async Task<JsonElement> ReportOf(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Token));
        return await response.ReadJsonAsync(Token);
    }

    private static string SyncBody(string token) =>
        $"""
        <d:sync-collection xmlns:d="DAV:"><d:sync-token>{token}</d:sync-token><d:sync-level>1</d:sync-level><d:prop><d:getetag/></d:prop></d:sync-collection>
        """;

    private static async Task<string> SyncTokenAsync(HttpClient client, string href, string token)
    {
        using var response = await client.SendAsync(Report(href, SyncBody(token)), Token);
        return (await MultistatusAsync(response)).Root?.Element(WebDav + "sync-token")?.Value ?? string.Empty;
    }
}
