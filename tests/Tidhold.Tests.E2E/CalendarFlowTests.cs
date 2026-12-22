using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AwesomeAssertions;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>Calendars and address books from the Account page, and the app password that opens them (ADR 0045).</summary>
public sealed class CalendarFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Calendars_WhenCreatedRenamedAndDeleted_ShowTheAddressesAppsUse()
    {
        var password = $"Cal-{Guid.NewGuid():N}";
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        page.Dialog += async (_, dialog) => await dialog.AcceptAsync();
        await fixture.InviteAndChoosePasswordAsync(page, "caluser", "Cal user", password);
        await (await SignInPage.OpenAsync(page, fixture.BaseAddress)).SignInWithPasswordAsync("caluser", password);
        await Expect(TidholdE2EFixture.SignedInAs(page, "Cal user")).ToBeVisibleAsync();
        var account = await AccountPage.OpenAsync(page, fixture.BaseAddress);

        await account.CreateCollectionAsync("Calendar", "Work");
        await account.RenameCollectionAsync("Work", "Office");
        var appPassword = await account.CreateAppPasswordAsync("Phone", password, opens: "My calendars and contacts");
        var home = await PropfindAsync("caluser", appPassword, "/dav-calendars/");
        var files = await PropfindAsync("caluser", appPassword, "/dav/");
        await account.DeleteCollectionAsync("Office");

        await Expect(account.Calendars).ToContainTextAsync($"{fixture.BaseAddress.GetLeftPart(UriPartial.Authority)}/dav-principal/");
        await Expect(account.Collection("Calendar")).ToContainTextAsync("/dav-calendars/");
        await Expect(account.Collection("Contacts")).ToContainTextAsync("/dav-contacts/");
        await Expect(account.AppPassword("Phone")).ToContainTextAsync("Opens your calendars and contacts");
        home.Status.Should().Be(HttpStatusCode.MultiStatus);
        home.Body.Should().Contain("<d:displayname>Office</d:displayname>");
        files.Status.Should().Be(HttpStatusCode.Forbidden);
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
