using System.IO.Compression;
using AwesomeAssertions;
using Tidhold.Sync.Desktop.Desk;

namespace Tidhold.Sync.Desktop.Tests;

public sealed class AppImageFileTests : IDisposable
{
    private readonly DirectoryInfo _place = Directory.CreateTempSubdirectory("tidhold-appimage-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Package => Path.Combine(_place.FullName, "package.nupkg");

    private string AppImage => Path.Combine(_place.FullName, "Tidhold Sync.AppImage");

    [Fact]
    public async Task ReplaceAsync_WhenThePackageHoldsOne_PutsItInPlace()
    {
        await PackAsync("lib/app/TidholdSync.AppImage");

        await AppImageFile.ReplaceAsync(Package, AppImage, Token);

        (await File.ReadAllTextAsync(AppImage, Token)).Should().Be("new");
        _place.EnumerateFiles().Should().HaveCount(2, "nothing is left beside it");
    }

    [Fact]
    public async Task ReplaceAsync_WhenThePackageHoldsNone_LeavesTheOldOne()
    {
        await PackAsync("lib/app/other");

        await FluentActions.Awaiting(() => AppImageFile.ReplaceAsync(Package, AppImage, Token)).Should().ThrowAsync<InvalidDataException>();

        (await File.ReadAllTextAsync(AppImage, Token)).Should().Be("old");
    }

    [Theory]
    [InlineData("/home/a/Sync.AppImage", "/tmp/.mount_a", "/tmp/.mount_a/usr/bin/sync", true)]
    [InlineData("/home/a/Terminal.AppImage", "/tmp/.mount_b", "/home/a/build/sync", false)]
    [InlineData("/home/a/Terminal.AppImage", "/tmp/.mount_b", "/tmp/.mount_bc/usr/bin/sync", false)]
    [InlineData("/home/a/Terminal.AppImage", null, "/home/a/build/sync", false)]
    [InlineData(null, null, "/home/a/build/sync", false)]
    public void Find_WhenTheVariablesAreOfAnotherProgram_FindsNone(string? appImage, string? folder, string program, bool isOurs)
    {
        AppImageFile.Find(appImage, folder, program).Should().Be(isOurs ? appImage : null);
    }

    public void Dispose() => _place.Delete(recursive: true);

    private async Task PackAsync(string name)
    {
        await File.WriteAllTextAsync(AppImage, "old", Token);
        await using var archive = await ZipFile.OpenAsync(Package, ZipArchiveMode.Create, Token);
        await using var content = await archive.CreateEntry(name).OpenAsync(Token);
        await content.WriteAsync("new"u8.ToArray(), Token);
    }
}
