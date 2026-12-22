using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AwesomeAssertions;
using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>Calendars and address books from their own screen, and the app password that opens them (ADR 0045).</summary>
public sealed class CalendarFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Calendars_WhenCreatedRenamedAndDeleted_ShowTheAddressesAppsUse()
    {
        var password = $"Cal-{Guid.NewGuid():N}";
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        await fixture.InviteAndChoosePasswordAsync(page, "caluser", "Cal user", password);
        await (await SignInPage.OpenAsync(page, fixture.BaseAddress)).SignInWithPasswordAsync("caluser", password);
        await Expect(TidholdE2EFixture.SignedInAs(page, "Cal user")).ToBeVisibleAsync();
        var calendars = await CalendarsPage.OpenAsync(page, fixture.BaseAddress);

        await calendars.CreateCollectionAsync("Calendar", "Work");
        await calendars.RenameCollectionAsync("Work", "Office");
        var account = await AccountPage.OpenAsync(page, fixture.BaseAddress);
        var appPassword = await account.CreateAppPasswordAsync("Phone", password, opens: "My calendars and contacts");
        var home = await PropfindAsync("caluser", appPassword, "/dav-calendars/");
        var files = await PropfindAsync("caluser", appPassword, "/dav/");
        await Expect(account.AppPassword("Phone")).ToContainTextAsync("Opens your calendars and contacts");
        calendars = await CalendarsPage.OpenAsync(page, fixture.BaseAddress);
        await calendars.DeleteCollectionAsync("Office");

        await Expect(calendars.Calendars).ToContainTextAsync($"{fixture.BaseAddress.GetLeftPart(UriPartial.Authority)}/dav-principal/");
        await Expect(calendars.Collection("Calendar")).ToContainTextAsync("/dav-calendars/");
        await Expect(calendars.Collection("Contacts")).ToContainTextAsync("/dav-contacts/");
        home.Status.Should().Be(HttpStatusCode.MultiStatus);
        home.Body.Should().Contain("<d:displayname>Office</d:displayname>");
        files.Status.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Calendar_WhenDeletedThenRestoredFromTheTrash_ComesBackToItsScreen()
    {
        var password = $"Cal-{Guid.NewGuid():N}";
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        await fixture.InviteAndChoosePasswordAsync(page, "caltrash", "Cal trash", password);
        await (await SignInPage.OpenAsync(page, fixture.BaseAddress)).SignInWithPasswordAsync("caltrash", password);
        await Expect(TidholdE2EFixture.SignedInAs(page, "Cal trash")).ToBeVisibleAsync();
        var calendars = await CalendarsPage.OpenAsync(page, fixture.BaseAddress);
        await calendars.CreateCollectionAsync("Calendar", "Holidays");

        await calendars.DeleteCollectionAsync("Holidays");
        var trash = await TrashPage.OpenAsync(page, fixture.BaseAddress);
        await Expect(trash.Row("Holidays")).ToContainTextAsync("Calendars and contacts · 0 events");
        await trash.RestoreAsync("Holidays");
        await Expect(trash.CollectionRestored).ToContainTextAsync("Holidays is back in");
        await Expect(trash.Row("Holidays")).ToHaveCountAsync(0);
        await trash.CollectionRestored.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Calendars and contacts" }).ClickAsync();

        await Expect(new CalendarsPage(page).Collection("Holidays")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Import_WhenAContactsFileIsChosen_ReportsTheCardsAdded()
    {
        await using var context = await fixture.NewContextAsync();
        var calendars = await SignedInCalendarsAsync(context, "calimport", "Cal import");
        var file = string.Concat(Card("Ana Lopez"), Card("Bruno Martin"), Card("Chloé Petit"));

        await calendars.ImportAsync("Contacts", "contacts.vcf", file);

        await Expect(calendars.ImportReport).ToContainTextAsync("contacts.vcf imported into Contacts");
        await Expect(calendars.ImportReport).ToContainTextAsync("3 new items added");
    }

    [Fact]
    public async Task Import_WhenACalendarFileIsChosen_ReportsTheEventsAdded()
    {
        await using var context = await fixture.NewContextAsync();
        var calendars = await SignedInCalendarsAsync(context, "calics", "Cal ics");
        const string file =
            "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Tests//EN\r\nMETHOD:PUBLISH\r\n"
            + "BEGIN:VEVENT\r\nUID:judo@example.org\r\nDTSTAMP:20261220T080000Z\r\nDTSTART:20261007T160000Z\r\nDTEND:20261007T173000Z\r\nRRULE:FREQ=WEEKLY\r\nSUMMARY:Judo\r\nEND:VEVENT\r\n"
            + "BEGIN:VEVENT\r\nUID:noel@example.org\r\nDTSTAMP:20261220T080000Z\r\nDTSTART;VALUE=DATE:20261225\r\nSUMMARY:Noël\r\nEND:VEVENT\r\n"
            + "END:VCALENDAR\r\n";

        await calendars.ImportAsync("Calendar", "family.ics", file);

        await Expect(calendars.ImportReport).ToContainTextAsync("2 new items added");
    }

    [Fact]
    public async Task Import_WhenOneCardIsNotValid_ListsItWithItsReason()
    {
        await using var context = await fixture.NewContextAsync();
        var calendars = await SignedInCalendarsAsync(context, "calbad", "Cal bad");
        var file = string.Concat(Card("Ana Lopez"), "BEGIN:VCARD\r\nVERSION:2.1\r\nFN:Old phone card\r\nEND:VCARD\r\n", Card("Bruno Martin"));

        await calendars.ImportAsync("Contacts", "mixed.vcf", file);

        await Expect(calendars.ImportReport).ToContainTextAsync("2 new items added");
        await Expect(calendars.ImportReport).ToContainTextAsync("1 item refused");
        await Expect(calendars.ImportRefusals).ToHaveCountAsync(1);
        await Expect(calendars.ImportRefusals.First).ToContainTextAsync("Old phone card");
        await Expect(calendars.ImportRefusals.First).ToContainTextAsync("A vCard version other than 3.0 and 4.0.");
    }

    private static string Card(string name) =>
        $"BEGIN:VCARD\r\nVERSION:3.0\r\nUID:urn:uuid:{Guid.NewGuid()}\r\nFN:{name}\r\nN:{name};;;;\r\nEND:VCARD\r\n";

    private async Task<CalendarsPage> SignedInCalendarsAsync(IBrowserContext context, string userName, string displayName)
    {
        var password = $"Cal-{Guid.NewGuid():N}";
        var page = await context.NewPageAsync();
        await fixture.InviteAndChoosePasswordAsync(page, userName, displayName, password);
        await (await SignInPage.OpenAsync(page, fixture.BaseAddress)).SignInWithPasswordAsync(userName, password);
        await Expect(TidholdE2EFixture.SignedInAs(page, displayName)).ToBeVisibleAsync();
        return await CalendarsPage.OpenAsync(page, fixture.BaseAddress);
    }

    private async Task<(HttpStatusCode Status, string Body)> PropfindAsync(string userName, string appPassword, string path)
    {
        using var client = new HttpClient { BaseAddress = fixture.BaseAddress };
        using var request = new HttpRequestMessage(new HttpMethod("PROPFIND"), path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{userName}:{appPassword}")));
        request.Headers.TryAddWithoutValidation("Depth", "1");
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }
}
