using Microsoft.Playwright;
using Tidhold.Server.Tests;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>Changing a second factor asks for the password and the current factor in one window (ADR 0077).</summary>
public sealed class SecondFactorChangeFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task TurnOff_WhenTheCodeOfTheAppIsGiven_TurnsTheAppOff()
    {
        var (context, account, password, key, _) = await WithAuthenticatorAsync("nina");
        await using var closing = context;

        await account.Authenticator.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Turn off" }).ClickAsync();
        await account.ConfirmIdentityAsync(password, "Code from your authenticator app", TotpCalculator.CodeFor(key, DateTimeOffset.UtcNow));

        await Expect(account.Authenticator.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Set up an authenticator app" })).ToBeVisibleAsync();
    }

    [Fact]
    public async Task TurnOff_WhenThePhoneIsLost_AcceptsARecoveryCode()
    {
        var (context, account, password, _, recoveryCode) = await WithAuthenticatorAsync("omar");
        await using var closing = context;

        await account.Authenticator.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Turn off" }).ClickAsync();
        await account.IdentityCheck.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Use a recovery code instead" }).ClickAsync();
        await account.ConfirmIdentityAsync(password, "Recovery code", "AAAAA-BBBBB");
        await Expect(account.IdentityCheck.GetByRole(AriaRole.Alert)).ToContainTextAsync("This recovery code does not match");
        await account.ConfirmIdentityAsync(password, "Recovery code", recoveryCode);

        await Expect(account.Authenticator.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Set up an authenticator app" })).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Passkey_WhenItIsTheOnlyFactor_IsAskedForBeforeItIsRemoved()
    {
        var (context, page, password) = await SignedInAsync("pia");
        await using var closing = context;
        await VirtualAuthenticator.AttachAsync(page);
        var account = await AccountPage.OpenAsync(page, fixture.BaseAddress);
        await account.AddPasskeyAsync("Phone", password);

        await account.Passkeys.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Remove", Exact = true }).ClickAsync();
        await account.Passkeys.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Remove this passkey" }).ClickAsync();
        await Expect(account.IdentityCheck).ToContainTextAsync("confirm with your passkey");
        await account.ConfirmIdentityAsync(password);

        await Expect(account.Passkeys.GetByRole(AriaRole.Cell, new LocatorGetByRoleOptions { Name = "Phone" })).ToHaveCountAsync(0);
        await Expect(account.Passkeys.GetByLabel("Current password")).ToBeVisibleAsync();
    }

    private async Task<(IBrowserContext Context, AccountPage Account, string Password, string Key, string RecoveryCode)> WithAuthenticatorAsync(string userName)
    {
        var (context, page, password) = await SignedInAsync(userName);
        var account = await AccountPage.OpenAsync(page, fixture.BaseAddress);
        var key = await account.StartAuthenticatorSetupAsync();
        await account.TurnOnAuthenticatorAsync(TotpCalculator.CodeFor(key, DateTimeOffset.UtcNow), password);
        var recoveryCode = await account.RecoveryCodes.GetByRole(AriaRole.Listitem).First.InnerTextAsync();
        return (context, account, password, key, recoveryCode.Trim());
    }

    private async Task<(IBrowserContext Context, IPage Page, string Password)> SignedInAsync(string userName)
    {
        var password = $"{userName}-{Guid.NewGuid():N}";
        var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        await fixture.InviteAndChoosePasswordAsync(page, userName, userName, password);
        await (await SignInPage.OpenAsync(page, fixture.BaseAddress)).SignInWithPasswordAsync(userName, password);
        await Expect(TidholdE2EFixture.SignedInAs(page, userName)).ToBeVisibleAsync();
        return (context, page, password);
    }
}
