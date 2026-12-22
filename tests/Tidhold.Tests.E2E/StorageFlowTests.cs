using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>Adding a disk and moving a user's files to it from the administration (ADR 0013).</summary>
public sealed class StorageFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>, IDisposable
{
    private readonly DirectoryInfo disk = Directory.CreateTempSubdirectory("tidhold-e2e-disk-");

    [Fact]
    public async Task MoveFiles_WhenAskedFromTheStorageTab_MovesTheFilesAndKeepsThemReadable()
    {
        var userName = $"mia{Guid.NewGuid():N}"[..12];
        var (context, page) = await fixture.SignInNewUserAsync(userName);
        await using var _ = context;
        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await files.UploadAsync("moved.txt", [4, 2]);
        var administration = await AdministrationPage.OpenAsync(await fixture.GetAdministratorPageAsync(), fixture.BaseAddress, "Storage");
        var location = $"Disk {Guid.NewGuid():N}"[..10];

        await administration.AddLocationAsync(location, disk.FullName);
        await administration.MoveFilesAsync(userName, location);

        await Expect(administration.Move(userName)).ToContainTextAsync("Done", new LocatorAssertionsToContainTextOptions { Timeout = 30_000 });
        Assert.Single(Directory.GetFiles(disk.FullName, "moved.txt", SearchOption.AllDirectories));
        await Expect((await FilesPage.OpenAsync(page, fixture.BaseAddress)).FileLink("moved.txt")).ToBeVisibleAsync();

        await administration.Move(userName).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Delete old copy" }).ClickAsync();
        await administration.ConfirmAsync("Delete old copy");

        await Expect(administration.Move(userName).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Delete old copy" })).ToHaveCountAsync(0);
    }

    public void Dispose() => disk.Delete(recursive: true);
}
