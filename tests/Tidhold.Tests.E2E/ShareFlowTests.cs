using AwesomeAssertions;
using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>Sharing a folder or a file from the explorer and opening it as the other account.</summary>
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
    public async Task Remove_WhenAPersonIsRemoved_AsksFirstAndTellsThemInTheirActivity()
    {
        var userName = $"eva{Guid.NewGuid():N}"[..12];
        var (context, page) = await fixture.SignInNewUserAsync(userName);
        await using var _ = context;
        var (folder, owner) = await CreateOwnFolderAsync();
        await owner.ShareAsync(folder, userName, "Can view");
        var remove = owner.SharePanel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = $"Remove {userName}", Exact = true });
        await remove.ClickAsync();
        var question = owner.Page.GetByRole(AriaRole.Alertdialog);
        await Expect(question).ToContainTextAsync($"Remove {userName} from the share of {folder}?");
        await question.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel", Exact = true }).ClickAsync();
        await Expect(remove).ToBeVisibleAsync();

        await owner.SharePanel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Stop sharing", Exact = true }).ClickAsync();
        await Expect(question).ToContainTextAsync($"These people lose access: {userName}.");
        await question.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel", Exact = true }).ClickAsync();
        await remove.ClickAsync();
        await question.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Remove", Exact = true }).ClickAsync();
        await Expect(owner.SharePanel.GetByText("Nobody else has access yet.")).ToBeVisibleAsync();

        await page.GotoAsync($"{fixture.BaseAddress}#/activity");
        await Expect(page.GetByText($"stopped sharing {folder} with you.")).ToBeVisibleAsync();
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

    [Fact]
    public async Task ShareOfAFile_WhenGivenEditRight_ShowsItAloneAndLetsTheOtherAccountReplaceIt()
    {
        var userName = $"lou{Guid.NewGuid():N}"[..12];
        var (context, page) = await fixture.SignInNewUserAsync(userName);
        await using var _ = context;
        var (folder, owner) = await CreateOwnFolderAsync();
        await owner.OpenFolderAsync(folder);
        await owner.UploadAsync("plan.pdf", [1, 1]);
        await owner.UploadAsync("private.pdf", [2, 2]);
        await owner.ShareAsync("plan.pdf", userName, "Can edit");

        var shared = await (await SharedPage.OpenAsync(page, fixture.BaseAddress)).OpenIncomingFileAsync("plan.pdf");
        await Expect(shared.FileLink("plan.pdf")).ToBeVisibleAsync();
        await Expect(page.GetByText("private.pdf")).ToHaveCountAsync(0);
        await Expect(shared.NewButton).ToHaveCountAsync(0);
        await Expect(shared.Row("plan.pdf").GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Delete plan.pdf" })).ToHaveCountAsync(0);

        await page.GetByLabel("File that replaces the shared one").SetInputFilesAsync(new FilePayload { Name = "plan v2.pdf", MimeType = "application/pdf", Buffer = [9, 9, 9] });
        await shared.Uploads.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Replace" }).First.ClickAsync();
        await Expect(shared.Row("plan.pdf")).ToContainTextAsync("3 B");

        (await owner.DownloadAsync("plan.pdf")).Should().Equal(9, 9, 9);
    }

    [Fact]
    public async Task ShareOfAFile_WhenGivenViewRight_OffersNoChange()
    {
        var userName = $"max{Guid.NewGuid():N}"[..12];
        var (context, page) = await fixture.SignInNewUserAsync(userName);
        await using var _ = context;
        var (folder, owner) = await CreateOwnFolderAsync();
        await owner.OpenFolderAsync(folder);
        await owner.UploadAsync("plan.pdf", [1, 1]);
        await owner.ShareAsync("plan.pdf", userName, "Can view");

        await (await SharedPage.OpenAsync(page, fixture.BaseAddress)).OpenIncomingFileAsync("plan.pdf");

        await Expect(page.GetByText("You can view and download this file")).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Replace the file" })).ToHaveCountAsync(0);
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
