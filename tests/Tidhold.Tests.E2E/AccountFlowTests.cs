using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AwesomeAssertions;
using Microsoft.Playwright;
using Tidhold.Server.Tests;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>The account and administration screens against a real server, from setup to second factors.</summary>
public sealed class AccountFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Administration_WhenSignedInWithAPasskey_ListsTheUsers()
    {
        var page = await fixture.GetAdministratorPageAsync();

        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Users");

        await Expect(administration.Users).ToContainTextAsync(TidholdE2EFixture.AdministratorUserName);
    }

    [Fact]
    public async Task AppPassword_WhenCreatedThenRevoked_OpensWebDavOnlyUntilRevoked()
    {
        var password = $"Dav-{Guid.NewGuid():N}";
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        await fixture.InviteAndChoosePasswordAsync(page, "davuser", "Dav user", password);
        await (await SignInPage.OpenAsync(page, fixture.BaseAddress)).SignInWithPasswordAsync("davuser", password);
        await Expect(TidholdE2EFixture.SignedInAs(page, "Dav user")).ToBeVisibleAsync();
        var account = await AccountPage.OpenAsync(page, fixture.BaseAddress);

        await Expect(account.AppPasswords).ToContainTextAsync($"{fixture.BaseAddress.GetLeftPart(UriPartial.Authority)}/dav/");
        var appPassword = await account.CreateAppPasswordAsync("Laptop", password);
        var whileValid = await PropfindAsync("davuser", appPassword);
        await account.RevokeAppPasswordAsync("Laptop");
        var afterRevoke = await PropfindAsync("davuser", appPassword);

        whileValid.Should().Be(HttpStatusCode.MultiStatus);
        afterRevoke.Should().Be(HttpStatusCode.Unauthorized);
        await Expect(account.NewAppPassword).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task AppPassword_WhenLimitedToAFolder_OpensThatFolderOnly()
    {
        var password = $"Vault-{Guid.NewGuid():N}";
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        await fixture.InviteAndChoosePasswordAsync(page, "vaultuser", "Vault user", password);
        await (await SignInPage.OpenAsync(page, fixture.BaseAddress)).SignInWithPasswordAsync("vaultuser", password);
        await Expect(TidholdE2EFixture.SignedInAs(page, "Vault user")).ToBeVisibleAsync();
        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await files.UploadAsync("diary.txt", [1]);
        await files.CreateFolderAsync("KeePass");
        await files.OpenFolderAsync("KeePass");
        await files.UploadAsync("passwords.kdbx", [2, 2]);
        var account = await AccountPage.OpenAsync(page, fixture.BaseAddress);

        var appPassword = await account.CreateAppPasswordAsync("Phone", password, "KeePass");
        var inside = await GetAsync("vaultuser", appPassword, "/dav/passwords.kdbx");
        var outside = await GetAsync("vaultuser", appPassword, "/dav/diary.txt");
        var shares = await GetAsync("vaultuser", appPassword, "/dav-shares/");

        await Expect(account.AppPassword("Phone")).ToContainTextAsync("Opens KeePass only");
        inside.Should().Be(HttpStatusCode.OK);
        outside.Should().Be(HttpStatusCode.NotFound);
        shares.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AppPassword_WhenAFileIsPicked_OpensItsFolderAndGivesTheAddressOfTheFile()
    {
        var password = $"Pick-{Guid.NewGuid():N}";
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        await fixture.InviteAndChoosePasswordAsync(page, "pickuser", "Pick user", password);
        await (await SignInPage.OpenAsync(page, fixture.BaseAddress)).SignInWithPasswordAsync("pickuser", password);
        await Expect(TidholdE2EFixture.SignedInAs(page, "Pick user")).ToBeVisibleAsync();
        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await files.UploadAsync("diary.txt", [1]);
        await files.CreateFolderAsync("KeePass");
        await files.OpenFolderAsync("KeePass");
        await files.UploadAsync("my base.kdbx", [2, 2]);
        var account = await AccountPage.OpenAsync(page, fixture.BaseAddress);

        var picker = await account.OpenAppPasswordPickerAsync();
        await Expect(picker.GetByRole(AriaRole.Button, new() { Name = "Choose this folder", Exact = true })).ToBeDisabledAsync();
        await picker.GetByRole(AriaRole.Button, new() { Name = "Open KeePass", Exact = true }).ClickAsync();
        await picker.GetByRole(AriaRole.Button, new() { Name = "Choose my base.kdbx", Exact = true }).ClickAsync();
        await Expect(account.AppPasswords).ToContainTextAsync("KeePass/my base.kdbx");
        var appPassword = await account.CreateAppPasswordAsync("Phone", password);
        var inside = await GetAsync("pickuser", appPassword, "/dav/my%20base.kdbx");
        var outside = await GetAsync("pickuser", appPassword, "/dav/diary.txt");

        await Expect(account.AppPasswords).ToContainTextAsync($"{fixture.BaseAddress.GetLeftPart(UriPartial.Authority)}/dav/my%20base.kdbx");
        await Expect(account.AppPassword("Phone")).ToContainTextAsync("Opens KeePass only");
        inside.Should().Be(HttpStatusCode.OK);
        outside.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AppPassword_WhenAFileOutsideAnyFolderIsPicked_SaysItOpensEverything()
    {
        var (context, page) = await fixture.SignInNewUserAsync($"top{Guid.NewGuid():N}"[..12]);
        await using var _ = context;
        await (await FilesPage.OpenAsync(page, fixture.BaseAddress)).UploadAsync("base.kdbx", [2]);
        var account = await AccountPage.OpenAsync(page, fixture.BaseAddress);

        var picker = await account.OpenAppPasswordPickerAsync();
        await picker.GetByRole(AriaRole.Button, new() { Name = "Choose base.kdbx", Exact = true }).ClickAsync();

        await Expect(account.AppPasswords).ToContainTextAsync("base.kdbx is not in a folder, so this password will open all your files");
    }

    [Fact]
    public async Task AppPassword_WhenItsFolderIsDeleted_SaysItOpensNothing()
    {
        var password = $"Gone-{Guid.NewGuid():N}";
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        await fixture.InviteAndChoosePasswordAsync(page, "goneuser", "Gone user", password);
        await (await SignInPage.OpenAsync(page, fixture.BaseAddress)).SignInWithPasswordAsync("goneuser", password);
        await Expect(TidholdE2EFixture.SignedInAs(page, "Gone user")).ToBeVisibleAsync();
        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await files.CreateFolderAsync("KeePass");
        var account = await AccountPage.OpenAsync(page, fixture.BaseAddress);
        var appPassword = await account.CreateAppPasswordAsync("Phone", password, "KeePass");

        files = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await files.DeleteAsync("KeePass");
        await Expect(files.FolderLink("KeePass")).ToHaveCountAsync(0);
        await files.CreateFolderAsync("KeePass");
        account = await AccountPage.OpenAsync(page, fixture.BaseAddress);
        var listing = await PropfindAsync("goneuser", appPassword);

        await Expect(account.AppPassword("Phone")).ToContainTextAsync("KeePass was deleted or replaced. This password opens nothing.");
        listing.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task HidePresence_WhenTicked_StaysHiddenAfterReloading()
    {
        var (context, page) = await fixture.SignInNewUserAsync($"pres{Guid.NewGuid():N}"[..12]);
        await using var _ = context;
        var account = await AccountPage.OpenAsync(page, fixture.BaseAddress);

        await account.HidePresence.CheckAsync();
        await Expect(account.HidePresence).ToBeEnabledAsync();
        await page.ReloadAsync();

        await Expect(account.HidePresence).ToBeCheckedAsync();
    }

    [Fact]
    public async Task Invitation_WhenTheUserChoosesAPassword_LetsThemSignIn()
    {
        var password = $"Ana-{Guid.NewGuid():N}";
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();

        await fixture.InviteAndChoosePasswordAsync(page, "ana", "Ana", password);
        var signIn = await SignInPage.OpenAsync(page, fixture.BaseAddress);
        await signIn.SignInWithPasswordAsync("ana", password);

        await Expect(TidholdE2EFixture.SignedInAs(page, "Ana")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Authenticator_WhenTurnedOn_AsksForItsCodeAtSignIn()
    {
        var password = $"Ben-{Guid.NewGuid():N}";
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        await fixture.InviteAndChoosePasswordAsync(page, "ben", "Ben", password);
        await (await SignInPage.OpenAsync(page, fixture.BaseAddress)).SignInWithPasswordAsync("ben", password);
        await Expect(TidholdE2EFixture.SignedInAs(page, "Ben")).ToBeVisibleAsync();

        var account = await AccountPage.OpenAsync(page, fixture.BaseAddress);
        var key = await account.StartAuthenticatorSetupAsync();
        await account.TurnOnAuthenticatorAsync(TotpCalculator.CodeFor(key, DateTimeOffset.UtcNow), password);
        await Expect(account.RecoveryCodes.GetByRole(AriaRole.Listitem)).ToHaveCountAsync(10);
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "I saved them" }).ClickAsync();
        await new HeaderBar(page).SignOutAsync();
        var signIn = new SignInPage(page);
        await signIn.SignInWithPasswordAsync("ben", password);
        await signIn.EnterAuthenticatorCodeAsync(TotpCalculator.CodeFor(key, DateTimeOffset.UtcNow));

        await Expect(TidholdE2EFixture.SignedInAs(page, "Ben")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Groups_WhenAMemberIsAdded_ShowsThemInTheGroup()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Groups");

        await administration.CreateGroupAsync("Family");
        await administration.AddMemberAsync("Family", $"{TidholdE2EFixture.AdministratorDisplayName} ({TidholdE2EFixture.AdministratorUserName})");

        await Expect(administration.Group("Family").GetByRole(AriaRole.Listitem)).ToContainTextAsync(TidholdE2EFixture.AdministratorDisplayName);
    }

    [Fact]
    public async Task Groups_WhenDeletionIsConfirmed_RemovesTheGroup()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Groups");
        await administration.CreateGroupAsync("Neighbours");

        await administration.AskToDeleteGroupAsync("Neighbours");
        await Expect(administration.Confirmation).ToContainTextAsync("Delete the group Neighbours?");
        await administration.AnswerConfirmationAsync("Delete");

        await Expect(administration.Group("Neighbours")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Groups_WhenDeletionIsCancelled_KeepsTheGroup()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Groups");
        await administration.CreateGroupAsync("Cousins");

        await administration.AskToDeleteGroupAsync("Cousins");
        await administration.AnswerConfirmationAsync("Cancel");

        await Expect(administration.Confirmation).ToHaveCountAsync(0);
        await Expect(administration.Group("Cousins")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task BlockList_WhenANetworkIsBlockedThenUnblocked_ListsItThenClearsIt()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Blocked networks");

        await administration.BlockAsync("203.0.113.0/24", "scanner");
        await Expect(page.GetByRole(AriaRole.Cell, new PageGetByRoleOptions { Name = "203.0.113.0/24" })).ToBeVisibleAsync();
        await administration.ClickInRowAsync(administration.BlockedNetwork("203.0.113.0/24"), "Unblock");
        await Expect(administration.Confirmation).ToContainTextAsync("Unblock 203.0.113.0/24?");
        await administration.AnswerConfirmationAsync("Unblock");

        await Expect(page.GetByText("No network is blocked.")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task SignIn_WhenThePasswordIsWrong_ShowsTheFailure()
    {
        await fixture.GetAdministratorPageAsync();
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();

        var signIn = await SignInPage.OpenAsync(page, fixture.BaseAddress);
        await signIn.SignInWithPasswordAsync(TidholdE2EFixture.AdministratorUserName, "not the password at all");

        await Expect(signIn.Error).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Link_WhenTheTokenIsUnknown_SaysTheLinkIsNotValid()
    {
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();

        await page.GotoAsync(new Uri(fixture.BaseAddress, "#/link/unknown-token").ToString());

        await Expect(new LinkPage(page).Heading).ToHaveTextAsync("Link not valid");
    }

    private async Task<HttpStatusCode> GetAsync(string userName, string appPassword, string path)
    {
        using var client = new HttpClient { BaseAddress = fixture.BaseAddress };
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{userName}:{appPassword}")));
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    private async Task<HttpStatusCode> PropfindAsync(string userName, string appPassword)
    {
        using var client = new HttpClient { BaseAddress = fixture.BaseAddress };
        using var request = new HttpRequestMessage(new HttpMethod("PROPFIND"), "/dav/");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{userName}:{appPassword}")));
        request.Headers.Add("Depth", "0");
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }
}
