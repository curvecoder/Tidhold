using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>Deleting accounts, removing their files and setting limits from the details panel of the administration.</summary>
public sealed class AccountRemovalFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task DeleteAccount_WhenConfirmed_KeepsTheFilesUntilTheyAreRemoved()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Users");
        await administration.InviteAsync("dora", "Dora");

        await administration.DeleteUserAsync("dora", fixture.AdministratorPassword);

        await Expect(administration.User("dora")).ToHaveCountAsync(0);
        await Expect(administration.DeletedAccounts).ToContainTextAsync("dora");
        await administration.ClickInRowAsync(administration.DeletedAccount("dora"), "Remove files");
        await Expect(administration.Confirmation).ToContainTextAsync("Delete the files of dora for good?");
        await administration.AnswerConfirmationAsync("Remove files");
        await Expect(administration.DeletedAccount("dora")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task RemoveFiles_WhenCancelledInTheDialog_KeepsTheDeletedAccount()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Users");
        await administration.InviteAsync("hugo", "Hugo");
        await administration.DeleteUserAsync("hugo", fixture.AdministratorPassword);

        await administration.ClickInRowAsync(administration.DeletedAccount("hugo"), "Remove files");
        await administration.AnswerConfirmationAsync("Cancel");

        await Expect(administration.Confirmation).ToHaveCountAsync(0);
        await Expect(administration.DeletedAccount("hugo")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task DeleteAccount_WhenCancelledInTheDialog_KeepsTheAccount()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Users");
        await administration.InviteAsync("fred", "Fred");
        await administration.OpenUserAsync("fred");
        await administration.ClickInPanelAsync("Delete the account");
        await Expect(administration.Confirmation).ToContainTextAsync("Delete the account fred?");

        await administration.AnswerConfirmationAsync("Cancel");

        await Expect(administration.Confirmation).ToHaveCountAsync(0);
        await Expect(administration.UserPanel).ToContainTextAsync("fred");
        await administration.CloseUserAsync();
        await Expect(administration.User("fred")).ToHaveCountAsync(1);
    }

    // The rule that keeps an active administrator cannot be reached from the screen outside a race, since the caller is one:
    // the server tests cover it. This one shows that the panel gives the reason the server sends for a refused change.
    [Fact]
    public async Task Disable_WhenItIsTheAdministratorsOwnAccount_ShowsTheServersReason()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Users");
        await administration.OpenUserAsync(TidholdE2EFixture.AdministratorUserName);

        await administration.ClickInPanelAsync("Disable the account");
        await administration.AnswerConfirmationAsync("Disable the account");

        await Expect(administration.UserPanel).ToContainTextAsync("Administrators cannot do this to their own account.");
        await administration.CloseUserAsync();
        await Expect(administration.User(TidholdE2EFixture.AdministratorUserName)).Not.ToContainTextAsync("Disabled");
    }

    [Fact]
    public async Task StorageLimit_WhenSetInThePanel_ShowsTheAccountsOwnLimitInTheTable()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Users");
        await administration.InviteAsync("eve", "Eve");
        await administration.OpenUserAsync("eve");

        await administration.SetLimitsAsync("2", "GB", "120");

        await Expect(administration.UserPanel.GetByRole(AriaRole.Status)).ToHaveTextAsync("Limits saved");
        await Expect(administration.UserPanel).ToContainTextAsync("0 B of 2 GB");
        await administration.CloseUserAsync();
        await Expect(administration.User("eve")).ToContainTextAsync("Own limit: 2 GB");
        await Expect(administration.User("eve")).ToContainTextAsync("Own request limit: 120");
    }

    [Fact]
    public async Task StorageLimit_WhenNotANumber_ShowsTheMessageUnderTheField()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Users");
        await administration.InviteAsync("gus", "Gus");
        await administration.OpenUserAsync("gus");

        await administration.SetLimitsAsync("ten", "GB", "");

        await Expect(administration.UserPanel.GetByLabel("Storage limit", new LocatorGetByLabelOptions { Exact = true })).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(administration.UserPanel).ToContainTextAsync("Type a number such as 10 or 1.5");
        await administration.CloseUserAsync();
        await Expect(administration.User("gus")).Not.ToContainTextAsync("Own limit");
    }

    [Fact]
    public async Task Account_WhenOpened_ShowsTheStorageUsed()
    {
        var page = await fixture.GetAdministratorPageAsync();

        await AccountPage.OpenAsync(page, fixture.BaseAddress);

        await Expect(page.GetByText("Storage:")).ToBeVisibleAsync();
    }
}
