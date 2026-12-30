using System.Net;
using System.Xml.Linq;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;
using static Tidhold.Server.Tests.PimTestClients;

namespace Tidhold.Server.Tests;

/// <summary>
/// The limits that keep one client of calendars and contacts from exhausting the server: nesting of XML bodies, sync pages,
/// multigets read by batches, the storage quota, dates out of range and the number of collections (ADR 0045).
/// </summary>
public sealed class CalendarLimitsTests
{
    // Deep enough to pass the limit, shallow enough that the server before the fix answers instead of overflowing its stack.
    private const int NestingDepth = 200;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("PROPPATCH", "calendar")]
    [InlineData("PROPFIND", "calendar")]
    [InlineData("multiget", "calendar")]
    [InlineData("sync", "calendar")]
    [InlineData("query", "addressbook")]
    public async Task Request_WhenTheBodyNestsTooDeeply_IsRefusedWith400(string kind, string collectionKind)
    {
        using var test = await PimTestAccount.StartAsync();
        var collection = await FirstCollectionAsync(test.Client, string.Equals(collectionKind, "calendar", StringComparison.Ordinal) ? "/dav-calendars/" : "/dav-contacts/");
        var nested = string.Concat(Enumerable.Repeat("<a>", NestingDepth)) + string.Concat(Enumerable.Repeat("</a>", NestingDepth));
        using var request = kind switch
        {
            "PROPPATCH" => Proppatch(collection, $"<d:propertyupdate xmlns:d=\"DAV:\"><d:set><d:prop><d:displayname>{nested}</d:displayname></d:prop></d:set></d:propertyupdate>"),
            "PROPFIND" => Propfind(collection, "0", $"<d:propfind xmlns:d=\"DAV:\"><d:prop>{nested}</d:prop></d:propfind>"),
            "multiget" => Report(collection, $"<c:calendar-multiget xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:caldav\"><d:prop><d:getetag/></d:prop><d:href>{nested}</d:href></c:calendar-multiget>"),
            "sync" => Report(collection, $"<d:sync-collection xmlns:d=\"DAV:\"><d:sync-token>{nested}</d:sync-token><d:sync-level>1</d:sync-level><d:prop><d:getetag/></d:prop></d:sync-collection>", "0"),
            _ => Report(collection, $"<card:addressbook-query xmlns:d=\"DAV:\" xmlns:card=\"urn:ietf:params:xml:ns:carddav\"><d:prop><d:getetag/></d:prop><card:filter><card:prop-filter name=\"FN\"><card:text-match>{nested}</card:text-match></card:prop-filter></card:filter></card:addressbook-query>"),
        };

        using var response = await test.Client.SendAsync(request, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Propfind_WhenThousandsOfUnknownPropertiesAreNamed_AnswersOnlyTheFirstOnes()
    {
        using var test = await PimTestAccount.StartAsync();
        var names = string.Concat(Enumerable.Range(0, 5000).Select(index => $"<x:p{index}/><x:same/>"));
        using var request = new HttpRequestMessage(new HttpMethod("PROPFIND"), "/dav-calendars/")
        {
            Content = new StringContent($"<d:propfind xmlns:d=\"DAV:\" xmlns:x=\"urn:example\"><d:prop><d:displayname/>{names}</d:prop></d:propfind>", System.Text.Encoding.UTF8, "application/xml"),
        };
        request.Headers.TryAddWithoutValidation("Depth", "0");

        using var response = await test.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.MultiStatus);
        text.Length.Should().BeLessThan(20_000, "every object of a collection repeats what it does not have");
    }

    [Fact]
    public async Task SyncCollection_WhenTheChangesPassTheLimit_AnswersThemByPagesUntilTheEnd()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumSyncResults", "3"));
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        for (var index = 0; index < 7; index++)
        {
            await PutAsync(client, $"{calendar}{index}.ics", Event($"event-{index}"));
        }

        var (pages, seen) = await SyncToTheEndAsync(client, calendar, Sync(string.Empty));

        pages.Should().HaveCount(3);
        pages.Should().AllSatisfy(page => page.Should().BeLessThanOrEqualTo(3));
        seen.Should().BeEquivalentTo(Enumerable.Range(0, 7).Select(index => $"{calendar}{index}.ics"));
    }

    [Fact]
    public async Task SyncCollection_WhenTheCollectionCameBackFromTheTrash_ReachesTheEndOfItsFirstReading()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumSyncResults", "2"));
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        for (var index = 0; index < 5; index++)
        {
            await PutAsync(client, $"{calendar}{index}.ics", Event($"event-{index}"));
        }

        // As a restore leaves it: no removal is known before the present revision.
        using (var scope = test.Factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().PimCollections
                .ExecuteUpdateAsync(update => update.SetProperty(collection => collection.PrunedRevision, collection => collection.Revision), Token);
        }

        var (pages, seen) = await SyncToTheEndAsync(client, calendar, Sync(string.Empty));

        pages.Should().Equal(2, 2, 1);
        seen.Should().HaveCount(5);
    }

    [Fact]
    public async Task SyncCollection_WhenAnObjectSentIsDeletedDuringTheFirstReading_TellsItInTheRest()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumSyncResults", "2"));
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        for (var index = 0; index < 3; index++)
        {
            await PutAsync(client, $"{calendar}{index}.ics", Event($"event-{index}"));
        }

        using var first = await client.SendAsync(Report(calendar, Sync(string.Empty), "0"), Token);
        var token = (await MultistatusAsync(first)).Root?.Element(WebDav + "sync-token")?.Value ?? string.Empty;
        (await client.DeleteAsync($"{calendar}0.ics", Token)).Dispose();

        var (_, seen) = await SyncToTheEndAsync(client, calendar, Sync(token));

        seen.Should().BeEquivalentTo($"{calendar}2.ics", $"{calendar}0.ics");
    }

    [Fact]
    public async Task SyncCollection_WhenTheClientGivesALimit_AnswersAtMostThatManyAndATokenToGoOn()
    {
        using var test = await PimTestAccount.StartAsync();
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        for (var index = 0; index < 5; index++)
        {
            await PutAsync(client, $"{calendar}{index}.ics", Event($"event-{index}"));
        }

        var (pages, seen) = await SyncToTheEndAsync(client, calendar, Sync(string.Empty, limit: 2));

        pages.Should().Equal(2, 2, 1);
        seen.Should().HaveCount(5);
    }

    [Fact]
    public async Task CalendarMultiget_WhenTheObjectsSpanSeveralReads_AnswersEachHrefInItsOrder()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:ObjectsPerRead", "2"));
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        for (var index = 0; index < 5; index++)
        {
            await PutAsync(client, $"{calendar}{index}.ics", Event($"event-{index}"));
        }

        string[] asked = [$"{calendar}4.ics", $"{calendar}missing.ics", $"{calendar}0.ics", $"{calendar}2.ics", $"{calendar}1.ics", $"{calendar}3.ics"];
        var hrefs = string.Concat(asked.Select(href => $"<d:href>{href}</d:href>"));
        var body = $"<c:calendar-multiget xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:caldav\"><d:prop><d:getetag/><c:calendar-data/></d:prop>{hrefs}</c:calendar-multiget>";

        using var response = await client.SendAsync(Report(calendar, body), Token);
        var document = await MultistatusAsync(response);

        Hrefs(document).Should().Equal(asked);
        Found(ResponseOf(document, $"{calendar}2.ics"), CalDav + "calendar-data").Value.Should().Contain("UID:event-2");
        (ResponseOf(document, $"{calendar}missing.ics").Element(WebDav + "status")?.Value ?? string.Empty).Should().Contain("404");
    }

    [Fact]
    public async Task Put_WhenTheAccountHasNoRoomLeft_IsRefusedWithQuotaNotExceeded()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Quotas:DefaultBytes", "600"));
        var calendar = await FirstCollectionAsync(test.Client, "/dav-calendars/");
        await PutAsync(test.Client, $"{calendar}small.ics", Event("small"));

        using var response = await test.Client.SendAsync(Put($"{calendar}large.ics", Event("large", extra: $"DESCRIPTION:{new string('x', 400)}"), create: true), Token);
        var body = await response.Content.ReadAsStringAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.InsufficientStorage);
        body.Should().Contain("quota-not-exceeded");
    }

    [Fact]
    public async Task Put_WhenAnEventIsReplacedAlmostAtTheQuota_CountsOnlyTheDifference()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Quotas:DefaultBytes", "600"));
        var calendar = await FirstCollectionAsync(test.Client, "/dav-calendars/");
        var text = Event("large", extra: $"DESCRIPTION:{new string('x', 250)}");
        await PutAsync(test.Client, $"{calendar}large.ics", text);

        using var response = await test.Client.SendAsync(Put($"{calendar}large.ics", text.Replace("SUMMARY:Test", "SUMMARY:Later", StringComparison.Ordinal)), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Put_AfterAnEventWasDeletedAtTheQuota_FindsItsRoomAgain()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Quotas:DefaultBytes", "600"));
        var calendar = await FirstCollectionAsync(test.Client, "/dav-calendars/");
        await PutAsync(test.Client, $"{calendar}first.ics", Event("first", extra: $"DESCRIPTION:{new string('x', 250)}"));
        (await test.Client.SendAsync(Delete($"{calendar}first.ics"), Token)).Dispose();

        using var response = await test.Client.SendAsync(Put($"{calendar}second.ics", Event("second", extra: $"DESCRIPTION:{new string('x', 250)}"), create: true), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task StorageUsage_WhenTheAccountKeepsEvents_CountsTheirBytes()
    {
        using var test = await PimTestAccount.StartAsync();
        var calendar = await FirstCollectionAsync(test.Client, "/dav-calendars/");
        var text = Event("counted", extra: $"DESCRIPTION:{new string('x', 5000)}");
        await PutAsync(test.Client, $"{calendar}counted.ics", text);

        var usage = await test.Session.GetJsonAsync("/api/account/storage");

        usage.GetProperty("usedBytes").GetInt64().Should().BeGreaterThanOrEqualTo(text.Length);
    }

    [Theory]
    [InlineData("DTSTART;VALUE=DATE:99991231", "DTEND;VALUE=DATE:99991231")]
    [InlineData("DTSTART:00010101T000000", "DTEND:00010101T010000")]
    [InlineData("DTSTART:20261222T100000Z", "DURATION:P99999999W")]
    public async Task Put_WhenATimeIsOutOfRange_IsRefusedAsNotValidCalendarData(string start, string end)
    {
        using var test = await PimTestAccount.StartAsync();
        var calendar = await FirstCollectionAsync(test.Client, "/dav-calendars/");
        var text = string.Join("\r\n", "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//Tests//EN", "BEGIN:VEVENT", "UID:far", "DTSTAMP:20261220T080000Z", start, end, "END:VEVENT", "END:VCALENDAR") + "\r\n";

        using var response = await test.Client.SendAsync(Put($"{calendar}far.ics", text, create: true), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync(Token)).Should().Contain("valid-calendar-data");
    }

    [Fact]
    public async Task CreateCollection_WhenManyArriveAtOnce_NeverPassesTheLimit()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumCollectionsPerAccount", "4"));

        var answers = await System.Threading.Tasks.Task.WhenAll(Enumerable.Range(0, 12).Select(index => test.Session.Api.PostAsync("/api/collections", new { kind = "calendar", name = $"C{index}" }, Token)));
        foreach (var answer in answers)
        {
            answer.Dispose();
        }

        (await test.Session.GetJsonAsync("/api/collections")).GetProperty("owned").GetArrayLength().Should().Be(4);
    }

    private static async Task<(List<int> Pages, List<string> Seen)> SyncToTheEndAsync(HttpClient client, string calendar, string firstBody)
    {
        var pages = new List<int>();
        var seen = new List<string>();
        var body = firstBody;
        for (var round = 0; round < 10; round++)
        {
            using var response = await client.SendAsync(Report(calendar, body, "0"), Token);
            var document = await MultistatusAsync(response);
            var objects = Hrefs(document).Where(href => !string.Equals(href, calendar, StringComparison.Ordinal)).ToList();
            pages.Add(objects.Count);
            seen.AddRange(objects);
            var truncated = document.Root?.Elements(WebDav + "response").Any(entry => string.Equals(entry.Element(WebDav + "href")?.Value, calendar, StringComparison.Ordinal)
                && (entry.Element(WebDav + "status")?.Value ?? string.Empty).Contains("507", StringComparison.Ordinal)) ?? false;
            if (!truncated)
            {
                return (pages, seen);
            }

            body = Sync(document.Root?.Element(WebDav + "sync-token")?.Value ?? string.Empty, limit: LimitOf(firstBody));
        }

        return (pages, seen);
    }

    private static int? LimitOf(string body) =>
        XDocument.Parse(body).Root?.Element(WebDav + "limit")?.Element(WebDav + "nresults") is { } limit ? int.Parse(limit.Value, System.Globalization.CultureInfo.InvariantCulture) : null;

    private static string Sync(string token, int? limit = null) =>
        $"""
        <d:sync-collection xmlns:d="DAV:"><d:sync-token>{token}</d:sync-token><d:sync-level>1</d:sync-level>{(limit is { } count ? $"<d:limit><d:nresults>{count}</d:nresults></d:limit>" : string.Empty)}<d:prop><d:getetag/></d:prop></d:sync-collection>
        """;

    private static async Task PutAsync(HttpClient client, string path, string text)
    {
        using var response = await client.SendAsync(Put(path, text, create: true), Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Token));
    }

    [Fact]
    public async Task Delete_WhenEventsComeAndGoWithoutEnd_KeepsABoundedMemoryOfThem()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumObjectsPerCollection", "3"));
        var client = test.Client;
        var calendar = await FirstCollectionAsync(client, "/dav-calendars/");
        for (var index = 0; index < 8; index++)
        {
            await PutAsync(client, $"{calendar}{index}.ics", Event($"event-{index}"));
            using var deleted = await client.DeleteAsync(new Uri($"{calendar}{index}.ics", UriKind.Relative), Token);
            deleted.EnsureSuccessStatusCode();
        }

        using var scope = test.Factory.Services.CreateScope();
        var known = await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().PimRemovals.CountAsync(Token);

        known.Should().BeLessThanOrEqualTo(4);
    }
}
