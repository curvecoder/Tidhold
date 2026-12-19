using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>Sharing a folder from the explorer and opening it as the other account.</summary>
public sealed class ShareFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Share_WhenGivenEditRight_LetsTheOtherAccountUploadIntoTheFolder()
    {
        // The invitation runs on the administrator's page, so the folder is opened afterwards.
        var userName = $"sam{Guid.NewGuid():N}"[..12];
        var (context, page) = await fixture.SignInNewUserAsync(userName);
        await using var _ = context;
        var (folder, owner) = await CreateOwnFolderAsync();

        await owner.ShareAsync(folder, userName, "Can edit");
        var shared = await (await SharedPage.OpenAsync(page, fixture.BaseAddress)).OpenIncomingAsync(folder);
        await shared.UploadAsync("from-sam.txt", [7, 7]);
        await owner.OpenFolderAsync(folder);

        await Expect(owner.FileLink("from-sam.txt")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Share_WhenGivenViewRight_HidesTheChanges()
    {
        // The invitation runs on the administrator's page, so the folder is opened afterwards.
        var userName = $"ivy{Guid.NewGuid():N}"[..12];
        var (context, page) = await fixture.SignInNewUserAsync(userName);
        await using var _ = context;
        var (folder, owner) = await CreateOwnFolderAsync();

        await owner.ShareAsync(folder, userName, "Can view");
        var shared = await (await SharedPage.OpenAsync(page, fixture.BaseAddress)).OpenIncomingAsync(folder);

        await Expect(page.GetByText("You can view and download in this folder")).ToBeVisibleAsync();
        await Expect(shared.UploadControl).ToHaveCountAsync(0);
    }

    private async Task<(string Folder, FilesPage Owner)> CreateOwnFolderAsync()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var folder = $"shared-{Guid.NewGuid():N}"[..15];
        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await files.CreateFolderAsync(folder);
        return (folder, files);
    }
}
