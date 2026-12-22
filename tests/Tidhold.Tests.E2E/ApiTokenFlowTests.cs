using AwesomeAssertions;
using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>API tokens, made by a person for themselves and by an administrator for a service account (ADR 0041).</summary>
public sealed class ApiTokenFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task ApiToken_WhenCreatedThenRevoked_IsShownOnceAndListedUntilRevoked()
    {
        var password = $"Tok-{Guid.NewGuid():N}";
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        await fixture.InviteAndChoosePasswordAsync(page, "tokenuser", "Token user", password);
        await (await SignInPage.OpenAsync(page, fixture.BaseAddress)).SignInWithPasswordAsync("tokenuser", password);
        await Expect(TidholdE2EFixture.SignedInAs(page, "Token user")).ToBeVisibleAsync();
        var account = await AccountPage.OpenAsync(page, fixture.BaseAddress);

        var token = await account.CreateApiTokenAsync("Backup", "files:read", password);

        token.Should().NotBeNullOrWhiteSpace();
        await Expect(account.ApiTokens).ToContainTextAsync("Copy it now. It will not be shown again.");
        await Expect(account.ApiToken("Backup")).ToContainTextAsync("files:read");
        await Expect(account.ApiToken("Backup")).ToContainTextAsync("Never used");
        await page.ReloadAsync();
        await Expect(account.ApiToken("Backup")).ToBeVisibleAsync();
        await Expect(account.NewApiToken).ToHaveCountAsync(0);

        await account.RevokeApiTokenAsync("Backup");

        await Expect(account.ApiTokens).ToContainTextAsync("No API token yet.");
    }

    [Fact]
    public async Task ServiceAccount_WhenAdministratorGivesItATokenThenRevokesAll_CountsTheTokens()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Users");

        await administration.CreateServiceAccountAsync("Home Assistant");
        await Expect(administration.User("Home Assistant")).ToContainTextAsync("Service");
        await administration.OpenUserAsync("Home Assistant");
        await Expect(administration.UserPanel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Create a reset link" })).ToHaveCountAsync(0);
        await Expect(administration.ApiTokenCount).ToHaveTextAsync("API tokens: 0");

        var token = await administration.CreateServiceTokenAsync("Automations", "chat:write");

        token.Should().NotBeNullOrWhiteSpace();
        await Expect(administration.ApiTokenCount).ToHaveTextAsync("API tokens: 1");
        await Expect(administration.UserPanel).ToContainTextAsync("chat:write");
        await administration.CloseUserAsync();
        await administration.OpenUserAsync("Home Assistant");
        await Expect(administration.NewApiToken).ToHaveCountAsync(0);

        await administration.ClickInPanelAsync("Revoke all tokens");
        await administration.AnswerConfirmationAsync("Revoke all tokens");

        await Expect(administration.ApiTokenCount).ToHaveTextAsync("API tokens: 0");
        await Expect(administration.UserPanel).ToContainTextAsync("No API token yet.");

        // The administrator page is shared by the tests of this class: a panel left open would cover the tabs they click.
        await administration.CloseUserAsync();
    }
}
