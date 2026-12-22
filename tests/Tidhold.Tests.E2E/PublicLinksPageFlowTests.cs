using System.Globalization;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>The page of every public link of the account (T43).</summary>
public sealed class PublicLinksPageFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Open_WhenTheAccountHasAShareLinkAndADropLink_ListsBothWithTheirKind()
    {
        var file = $"menu-{Guid.NewGuid():N}"[..13] + ".txt";
        var folder = $"party-{Guid.NewGuid():N}"[..14];
        var files = await FilesPage.OpenAsync(await fixture.GetAdministratorPageAsync(), fixture.BaseAddress);
        await files.UploadAsync(file, [1]);
        await files.CreateFolderAsync(folder);
        await files.CreateLinkAsync(file);
        await files.Page.ReloadAsync();
        await files.CreateLinkAsync(folder, drop: true);

        var links = await PublicLinksPage.OpenAsync(files.Page, fixture.BaseAddress);

        await Expect(links.Kind(file)).ToContainTextAsync("Share link");
        await Expect(links.Kind(folder)).ToContainTextAsync("Drop link");
        await Expect(links.State(file)).ToContainTextAsync("Active");
        await Expect(links.State(folder)).ToContainTextAsync("Active");
    }

    [Fact]
    public async Task Extend_WhenANewDayIsSaved_ShowsTheNewExpiry()
    {
        var file = $"lease-{Guid.NewGuid():N}"[..14] + ".txt";
        var files = await FilesPage.OpenAsync(await fixture.GetAdministratorPageAsync(), fixture.BaseAddress);
        await files.UploadAsync(file, [1]);
        await files.CreateLinkAsync(file);
        var links = await PublicLinksPage.OpenAsync(files.Page, fixture.BaseAddress);
        var day = DateTime.Today.AddDays(40);

        await links.ExtendAsync(file, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        await Expect(links.Expiry(file)).ToContainTextAsync(day.ToString("MMM d, yyyy", CultureInfo.GetCultureInfo("en-US")));
    }

    [Fact]
    public async Task Delete_WhenConfirmed_RemovesTheLinkAndItsAddressAnswersNotFound()
    {
        var file = $"draft-{Guid.NewGuid():N}"[..14] + ".txt";
        var files = await FilesPage.OpenAsync(await fixture.GetAdministratorPageAsync(), fixture.BaseAddress);
        await files.UploadAsync(file, [1]);
        var url = await files.CreateLinkAsync(file);
        var links = await PublicLinksPage.OpenAsync(files.Page, fixture.BaseAddress);
        await using var context = await fixture.NewContextAsync();
        var visitor = new PublicLinkPage(await context.NewPageAsync());

        await links.DeleteAsync(file);
        await visitor.Page.GotoAsync(url);

        await Expect(visitor.Heading).ToHaveTextAsync("This link does not work");
    }

    [Fact]
    public async Task Open_WhenAnotherAccountLooks_DoesNotShowTheOwnersLinks()
    {
        var file = $"bills-{Guid.NewGuid():N}"[..14] + ".txt";
        var files = await FilesPage.OpenAsync(await fixture.GetAdministratorPageAsync(), fixture.BaseAddress);
        await files.UploadAsync(file, [1]);
        await files.CreateLinkAsync(file);
        var (context, page) = await fixture.SignInNewUserAsync($"other{Guid.NewGuid():N}"[..13]);
        await using var _ = context;

        var links = await PublicLinksPage.OpenAsync(page, fixture.BaseAddress);

        await Expect(links.Empty).ToBeVisibleAsync();
        await Expect(page.GetByText(file)).ToHaveCountAsync(0);
    }
}
