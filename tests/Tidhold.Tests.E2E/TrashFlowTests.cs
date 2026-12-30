using AwesomeAssertions;
using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>Deleting goes to the trash, from where an entry is restored or deleted for good (ADR 0019).</summary>
public sealed class TrashFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Delete_ThenRestore_PutsTheFileBackInItsFolder()
    {
        var (files, folder) = await OpenOwnFolderAsync();
        var name = UniqueName();
        await files.UploadAsync(name, [1, 2, 3]);
        await DeleteAsync(files, name);

        var trash = await TrashPage.OpenAsync(files.Page, fixture.BaseAddress);
        await Expect(trash.Row(name)).ToContainTextAsync(folder);
        await trash.RestoreAsync(name);
        await Expect(trash.Restored).ToContainTextAsync($"{folder}/{name}");
        await Expect(trash.Row(name)).ToHaveCountAsync(0);
        await trash.Restored.GetByRole(AriaRole.Link).ClickAsync();

        await Expect(files.FileLink(name)).ToBeVisibleAsync();
    }

    [Fact]
    public async Task DeleteForGood_WhenConfirmed_RemovesTheEntryFromTheTrash()
    {
        var (files, _) = await OpenOwnFolderAsync();
        var name = UniqueName();
        await files.UploadAsync(name, [4]);
        await DeleteAsync(files, name);

        var trash = await TrashPage.OpenAsync(files.Page, fixture.BaseAddress);
        await Expect(trash.Row(name)).ToHaveCountAsync(1);
        await trash.DeleteForeverAsync(name);

        await Expect(trash.Row(name)).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Empty_WhenConfirmed_LeavesAnEmptyTrash()
    {
        var (files, _) = await OpenOwnFolderAsync();
        var first = UniqueName();
        var second = UniqueName();
        await files.UploadAsync(first, [5]);
        await files.UploadAsync(second, [6]);
        await DeleteAsync(files, first);
        await DeleteAsync(files, second);

        var trash = await TrashPage.OpenAsync(files.Page, fixture.BaseAddress);
        await Expect(trash.Row(second)).ToHaveCountAsync(1);
        await trash.EmptyAsync();

        await Expect(trash.Page.GetByText("The trash is empty.")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Empty_WhenMoreIsDeletedElsewhereAfterwards_ShowsItWithoutLeavingThePage()
    {
        var (files, _) = await OpenOwnFolderAsync();
        var (first, later) = (UniqueName(), UniqueName());
        await files.UploadAsync(first, [5]);
        await files.UploadAsync(later, [6]);
        await DeleteAsync(files, first);
        var page = await files.Page.Context.NewPageAsync();
        await page.Clock.InstallAsync();
        var trash = await TrashPage.OpenAsync(page, fixture.BaseAddress);
        await trash.EmptyAsync();
        await Expect(page.GetByText("The trash is empty.")).ToBeVisibleAsync();

        await DeleteAsync(files, later);
        await page.Clock.FastForwardAsync("01:00");

        await Expect(trash.Row(later)).ToHaveCountAsync(1);
        await Expect(trash.EmptyButton).ToBeEnabledAsync();
    }

    [Fact]
    public async Task Filter_WhenANameIsTyped_ShowsItAloneAndHidesTheButtonThatEmptiesEverything()
    {
        var (files, _) = await OpenOwnFolderAsync();
        var (wanted, other) = ("wanted-" + UniqueName(), "other-" + UniqueName());
        foreach (var name in new[] { wanted, other })
        {
            await files.UploadAsync(name, [4]);
            await DeleteAsync(files, name);
        }

        var trash = await TrashPage.OpenAsync(files.Page, fixture.BaseAddress);
        await Expect(trash.Row(other)).ToHaveCountAsync(1);

        await trash.Filter.PressSequentiallyAsync("WANTED-");

        await Expect(trash.Row(other)).ToHaveCountAsync(0);
        await Expect(trash.EmptyButton).ToBeHiddenAsync();
        await trash.RestoreAsync(wanted);
        await Expect(trash.Restored).ToContainTextAsync(wanted);
        await Expect(trash.Page.GetByText("Nothing in the trash matches this filter.")).ToBeVisibleAsync();
        await trash.Filter.FillAsync(string.Empty);
        await Expect(trash.Row(other)).ToHaveCountAsync(1);
        await Expect(trash.EmptyButton).ToBeVisibleAsync();
    }

    [Fact]
    public async Task DeleteForGood_WhileTheEntryIsBeingDeleted_ShowsItAndTakesItsActionsAway()
    {
        var (files, _) = await OpenOwnFolderAsync();
        var name = UniqueName();
        await files.UploadAsync(name, [8]);
        await DeleteAsync(files, name);
        var trash = await TrashPage.OpenAsync(files.Page, fixture.BaseAddress);
        await using var requests = await HeldRequests.OfDeletesAsync(files.Page, "**/api/trash/*");

        await trash.DeleteForeverAsync(name);

        await Expect(trash.Row(name)).ToContainTextAsync("Deleting…");
        await Expect(trash.Row(name).GetByRole(AriaRole.Button)).ToHaveCountAsync(0);
        await Expect(trash.EmptyButton).ToBeDisabledAsync();
        await Expect(trash.Announcement).ToHaveTextAsync($"Deleting {name}…");
        await Expect(trash.Announcement).ToBeFocusedAsync();
        requests.Release();
        await Expect(trash.Row(name)).ToHaveCountAsync(0);
        requests.Count.Should().Be(1);
    }

    [Fact]
    public async Task Empty_WhileTheTrashIsBeingEmptied_StillShowsItAfterAnotherPageWasOpened()
    {
        var (files, _) = await OpenOwnFolderAsync();
        var name = UniqueName();
        await files.UploadAsync(name, [9]);
        await DeleteAsync(files, name);
        var trash = await TrashPage.OpenAsync(files.Page, fixture.BaseAddress);
        await Expect(trash.Row(name)).ToHaveCountAsync(1);
        await using var requests = await HeldRequests.OfDeletesAsync(files.Page, "**/api/trash");
        await trash.EmptyAsync();
        await Expect(trash.EmptyingButton).ToBeDisabledAsync();
        await Expect(trash.Row(name).GetByRole(AriaRole.Button)).ToHaveCountAsync(0);

        // Only the part after # changes, so the interface is not loaded again and keeps what it is doing.
        await FilesPage.OpenAsync(files.Page, fixture.BaseAddress);
        await TrashPage.OpenAsync(files.Page, fixture.BaseAddress);

        await Expect(trash.EmptyingButton).ToBeDisabledAsync();
        requests.Release();
        await Expect(trash.Page.GetByText("The trash is empty.")).ToBeVisibleAsync();
        requests.Count.Should().Be(1);
    }

    [Fact]
    public async Task DeleteForGood_WhenTheServerRefuses_KeepsTheMessageOnScreen()
    {
        var (files, _) = await OpenOwnFolderAsync();
        var name = UniqueName();
        await files.UploadAsync(name, [10]);
        await DeleteAsync(files, name);
        var trash = await TrashPage.OpenAsync(files.Page, fixture.BaseAddress);

        // The first reading of the list is over, so that the one waited for below is the one after the refusal.
        await Expect(trash.Row(name)).ToHaveCountAsync(1);
        await using var requests = await HeldRequests.OfDeletesAsync(files.Page, "**/api/trash/*");
        await trash.DeleteForeverAsync(name);
        var reloaded = trash.Page.WaitForResponseAsync(response => response.Url.EndsWith("/api/trash", StringComparison.Ordinal));

        requests.Refuse();
        await reloaded;

        await Expect(trash.Row(name).GetByRole(AriaRole.Button)).ToHaveCountAsync(2);
        await Expect(trash.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("A file could not be deleted.");
    }

    [Fact]
    public async Task Empty_WhenTheServerRefusesWhileAnotherPageIsOpen_ShowsTheMessageOnReturn()
    {
        var (files, _) = await OpenOwnFolderAsync();
        var name = UniqueName();
        await files.UploadAsync(name, [11]);
        await DeleteAsync(files, name);
        var trash = await TrashPage.OpenAsync(files.Page, fixture.BaseAddress);
        await using var requests = await HeldRequests.OfDeletesAsync(files.Page, "**/api/trash");
        await trash.EmptyAsync();
        await Expect(trash.EmptyingButton).ToBeDisabledAsync();
        await FilesPage.OpenAsync(files.Page, fixture.BaseAddress);
        var refused = trash.Page.WaitForResponseAsync(response => response.Status == 409);

        requests.Refuse();
        await refused;
        await TrashPage.OpenAsync(files.Page, fixture.BaseAddress);

        await Expect(trash.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("A file could not be deleted.");
        await Expect(trash.EmptyButton).ToBeEnabledAsync();
    }

    [Fact]
    public async Task Empty_WhenCancelledInTheDialog_KeepsTheEntries()
    {
        var (files, _) = await OpenOwnFolderAsync();
        var name = UniqueName();
        await files.UploadAsync(name, [7]);
        await DeleteAsync(files, name);

        var trash = await TrashPage.OpenAsync(files.Page, fixture.BaseAddress);
        await Expect(trash.Row(name)).ToHaveCountAsync(1);
        await trash.EmptyButton.ClickAsync();
        await Expect(trash.Confirmation).ToContainTextAsync("Delete everything in the trash for good?");
        await trash.AnswerConfirmationAsync("Cancel");

        await Expect(trash.Confirmation).ToHaveCountAsync(0);
        await Expect(trash.Row(name)).ToHaveCountAsync(1);
    }

    // The delete request runs after the click: waiting for the row to leave the list keeps the trash page from opening first.
    private static async Task DeleteAsync(FilesPage files, string name)
    {
        await files.DeleteAsync(name);
        await Expect(files.FileLink(name)).ToHaveCountAsync(0);
    }

    private static string UniqueName() => $"trash-{Guid.NewGuid():N}.txt";

    private async Task<(FilesPage Files, string Folder)> OpenOwnFolderAsync()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var name = $"test-{Guid.NewGuid():N}";
        var home = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await home.ClearFinishedUploadsAsync();
        await home.CreateFolderAsync(name);
        await home.OpenFolderAsync(name);
        return (home, name);
    }
}
