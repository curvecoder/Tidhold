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

    [Fact]
    public async Task Search_WhenAnEarlierSearchEndsLast_ShowsItRunsThenKeepsTheAnswerOfTheLastOne()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await page.RouteAsync("**/api/files/search?q=slow", async route =>
        {
            await released.Task;
            await route.FulfillAsync(new RouteFulfillOptions
            {
                ContentType = "application/json",
                Body = """{"results":[{"share":null,"shareName":null,"ownerName":null,"path":"slow.txt","name":"slow.txt","isFolder":false,"size":1,"modifiedAt":"2026-12-27T10:00:00Z"}],"truncated":false}""",
            });
        });
        await FilesPage.OpenAsync(page, fixture.BaseAddress);
        var header = new HeaderBar(page);

        await header.SearchAsync("slow");
        await Expect(page.GetByText("Searching…")).ToBeVisibleAsync();
        await header.SearchAsync("no-such-name");
        await Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "no-such-name" })).ToBeVisibleAsync();
        var slowAnswer = page.WaitForResponseAsync("**/api/files/search?q=slow");
        released.SetResult();
        await slowAnswer;

        await Expect(page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Search results" })).ToHaveCountAsync(0);
        await page.UnrouteAsync("**/api/files/search?q=slow");
    }
}
