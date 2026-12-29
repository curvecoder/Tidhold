using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>A protected folder accepts new files and refuses changes until its owner unlocks it with a password (ADR 0076).</summary>
public sealed class ProtectedFolderFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Protect_ThenUnlock_LetsTheOwnerChangeTheFilesAgain()
    {
        var (context, files, password) = await OpenFilesOfNewUserAsync();
        await using var closing = context;
        await files.CreateFolderAsync("Photos");
        await files.OpenFolderAsync("Photos");
        await files.UploadAsync("first.jpg", [1]);
        await files.FolderPath.GetByRole(AriaRole.Link).First.ClickAsync();

        await files.ProtectAsync("Photos");

        await Expect(files.Table.GetByText("Protected folder")).ToBeVisibleAsync();
        await Expect(files.DeleteButton("Photos")).ToHaveCountAsync(0);
        await files.OpenFolderAsync("Photos");
        await Expect(files.Protection).ToContainTextAsync("Photos is protected");
        await Expect(files.DeleteButton("first.jpg")).ToHaveCountAsync(0);
        await files.UploadAsync("second.jpg", [2]);

        await files.UnlockAsync(password);

        await Expect(files.Protection).ToContainTextAsync("Photos is unlocked until");
        await files.RenameAsync("first.jpg", "renamed.jpg");
        await Expect(files.FileLink("renamed.jpg")).ToBeVisibleAsync();

        await files.Protection.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Lock now" }).ClickAsync();
        await Expect(files.DeleteButton("renamed.jpg")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Unlock_WhenThePasswordIsWrong_LeavesTheFolderProtected()
    {
        var (context, files, _) = await OpenFilesOfNewUserAsync();
        await using var closing = context;
        await files.CreateFolderAsync("Papers");
        await files.ProtectAsync("Papers");
        await files.OpenFolderAsync("Papers");

        await files.UnlockAsync("not-the-password");

        await Expect(files.Page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Alert)).ToBeVisibleAsync();
        await files.Page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel" }).ClickAsync();
        await Expect(files.Protection).ToContainTextAsync("Papers is protected");
    }

    [Fact]
    public async Task StopProtecting_WhenUnlocked_RemovesTheProtection()
    {
        var (context, files, password) = await OpenFilesOfNewUserAsync();
        await using var closing = context;
        await files.CreateFolderAsync("Scans");
        await files.ProtectAsync("Scans");
        await files.OpenFolderAsync("Scans");
        await files.UnlockAsync(password);

        await files.Protection.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Stop protecting" }).ClickAsync();

        await Expect(files.Protection).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Unlock_WhenTheAccountHasAPasskey_AsksForItToo()
    {
        var files = await FilesPage.OpenAsync(await fixture.GetAdministratorPageAsync(), fixture.BaseAddress);
        await files.CreateFolderAsync("Archives");
        await files.ProtectAsync("Archives");
        await files.OpenFolderAsync("Archives");
        await files.Protection.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Unlock" }).ClickAsync();
        await Expect(files.Page.GetByRole(AriaRole.Dialog)).ToContainTextAsync("confirm with your passkey");
        await files.Page.Keyboard.PressAsync("Escape");

        await files.UnlockAsync(fixture.AdministratorPassword);

        await Expect(files.Protection).ToContainTextAsync("Archives is unlocked until");
    }

    private async Task<(IBrowserContext Context, FilesPage Files, string Password)> OpenFilesOfNewUserAsync()
    {
        var name = $"keeper{Guid.NewGuid():N}"[..14];
        var password = $"{name}-{Guid.NewGuid():N}";
        var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        await fixture.InviteAndChoosePasswordAsync(page, name, name, password);
        await (await SignInPage.OpenAsync(page, fixture.BaseAddress)).SignInWithPasswordAsync(name, password);
        await Expect(TidholdE2EFixture.SignedInAs(page, name)).ToBeVisibleAsync();
        return (context, await FilesPage.OpenAsync(page, fixture.BaseAddress), password);
    }
}
