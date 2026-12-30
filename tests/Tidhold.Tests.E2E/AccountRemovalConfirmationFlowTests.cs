using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>Deleting an account asks for the password again. In a fixture of its own, since a confirmation lasts for the session.</summary>
public sealed class AccountRemovalConfirmationFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task DeleteAccount_WhenThePasswordIsNotGiven_KeepsTheAccount()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Users");
        await administration.InviteAsync("ines", "Ines");
        await administration.OpenUserAsync("ines");
        await administration.ClickInPanelAsync("Delete the account");
        await administration.AnswerConfirmationAsync("Delete the account");
        await Expect(administration.Reauthentication).ToBeVisibleAsync();

        await administration.Reauthentication.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel", Exact = true }).ClickAsync();

        await Expect(administration.Reauthentication).ToBeHiddenAsync();
        await Expect(administration.UserPanel).ToContainTextAsync("ines");
        await administration.CloseUserAsync();
        await Expect(administration.User("ines")).ToHaveCountAsync(1);
        await Expect(administration.DeletedAccounts).ToHaveCountAsync(0);
    }
}
