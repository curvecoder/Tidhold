using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>The Allowed networks tab of the administration (ADR 0039).</summary>
public sealed class AllowedNetworksFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    private const string SignedInArea = "signed-in-area";
    private const string HomeNetwork = "192.168.68.0/24";

    [Fact]
    public async Task SignedInArea_WhenNetworksAreAddedAndRemoved_AsksForThePasswordAndRefusesToLeaveTheAdministratorOut()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Allowed networks");
        var list = administration.AllowedNetworkList(SignedInArea);
        var ownAddress = await OwnAddressAsync(page);
        var ownNetwork = ownAddress + (ownAddress.Contains(':', StringComparison.Ordinal) ? "/128" : "/32");

        await administration.AllowMyAddressAsync(SignedInArea);
        await administration.ConfirmWithPasskeyAsync(fixture.AdministratorPassword);
        await Expect(administration.AllowedNetwork(SignedInArea, ownNetwork)).ToBeVisibleAsync();
        await administration.AllowNetworkAsync(SignedInArea, HomeNetwork);
        await Expect(administration.AllowedNetwork(SignedInArea, HomeNetwork)).ToBeVisibleAsync();

        await administration.RemoveAllowedNetworkAsync(SignedInArea, ownNetwork);
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("does not contain your own address");
        await Expect(administration.AllowedNetwork(SignedInArea, ownNetwork)).ToBeVisibleAsync();

        await administration.RemoveAllowedNetworkAsync(SignedInArea, HomeNetwork);
        await Expect(administration.AllowedNetwork(SignedInArea, HomeNetwork)).ToHaveCountAsync(0);
        await administration.RemoveAllowedNetworkAsync(SignedInArea, ownNetwork);
        await Expect(list.GetByText("Empty list: every network is allowed.")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task BlockList_WhenAnAddressIsBannedAutomatically_ShowsItMarkedWithItsLockouts()
    {
        var page = await fixture.GetAdministratorPageAsync();
        await fixture.BanAutomaticallyAsync("198.51.100.23", lockouts: 3);

        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Blocked networks");

        await Expect(administration.BlockedNetwork("198.51.100.23/32")).ToContainTextAsync("Automatic");
        await Expect(administration.BlockedNetwork("198.51.100.23/32")).ToContainTextAsync("3 lockouts in 24 h");
        await administration.ClickInRowAsync(administration.BlockedNetwork("198.51.100.23/32"), "Unblock");
        await administration.AnswerConfirmationAsync("Unblock");
        await Expect(administration.BlockedNetwork("198.51.100.23/32")).ToHaveCountAsync(0);
    }

    // The address the server sees for the browser, shown at the top of the tab, which the list must contain.
    private static async Task<string> OwnAddressAsync(IPage page)
    {
        var sentence = await page.GetByText("Tidhold sees your address as").TextContentAsync() ?? string.Empty;
        var start = sentence.IndexOf(" as ", StringComparison.Ordinal) + 4;
        return sentence[start..sentence.IndexOf(". ", start, StringComparison.Ordinal)];
    }
}
