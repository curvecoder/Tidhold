using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>Deleting accounts, removing their files and setting storage limits from the administration.</summary>
public sealed class AccountRemovalFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task DeleteAccount_WhenConfirmed_KeepsTheFilesUntilTheyAreRemoved()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Users");
        await administration.InviteAsync("dora", "Dora");

        await administration.ClickInRowAsync(administration.User("dora"), "Delete account");

        await Expect(administration.User("dora")).ToHaveCountAsync(0);
        await Expect(administration.DeletedAccounts).ToContainTextAsync("dora");
        await administration.ClickInRowAsync(administration.DeletedAccounts.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = "dora" }), "Remove files");
        await Expect(administration.DeletedAccounts).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task StorageLimit_WhenSet_ShowsTheAccountsOwnLimit()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Users");
        await administration.InviteAsync("eve", "Eve");
        fixture.NextPromptAnswer = "2 GB";

        await administration.ClickInRowAsync(administration.User("eve"), "Storage limit");

        await Expect(administration.User("eve")).ToContainTextAsync("Own limit: 2 GB");
        await Expect(administration.User("eve")).ToContainTextAsync("0 B of 2 GB");
    }

    [Fact]
    public async Task Account_WhenOpened_ShowsTheStorageUsed()
    {
        var page = await fixture.GetAdministratorPageAsync();

        await AccountPage.OpenAsync(page, fixture.BaseAddress);

        await Expect(page.GetByText("Storage:")).ToBeVisibleAsync();
    }
}
