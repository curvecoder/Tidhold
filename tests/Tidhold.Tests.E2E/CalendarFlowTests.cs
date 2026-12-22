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
