using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>The search field of the top bar finds files by name and opens their folder (ADR 0030).</summary>
public sealed class SearchFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Search_FromTheTopBar_FindsTheFileAndOpensItsFolder()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var folder = $"test-{Guid.NewGuid():N}";
        var name = $"searched-{Guid.NewGuid():N}.txt";
        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await files.ClearFinishedUploadsAsync();
        await files.CreateFolderAsync(folder);
        await files.OpenFolderAsync(folder);
        await files.UploadAsync(name, [1, 2, 3]);

        var header = new HeaderBar(page);
        await header.SearchAsync(name[..20]);

        var result = page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Search results" }).GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = name, Exact = true });
        await Expect(result).ToBeVisibleAsync();
        await result.ClickAsync();

        await Expect(files.FileLink(name)).ToBeVisibleAsync();
    }
}
