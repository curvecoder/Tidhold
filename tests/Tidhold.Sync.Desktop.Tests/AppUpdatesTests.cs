using System.ComponentModel;
using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using Tidhold.Sync.Desktop.Desk;
using Tidhold.Sync.Desktop.Shell;
using Velopack;

namespace Tidhold.Sync.Desktop.Tests;

public sealed class AppUpdatesTests : IDisposable
{
    private readonly DirectoryInfo _place = Directory.CreateTempSubdirectory("tidhold-updates-");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task CreateSearchTimer_WhenTheSettingsForbidIt_NeverRuns(bool isAllowed) => WithoutScreen.RunAsync(() =>
    {
        var timer = DesktopApplication.CreateSearchTimer(new SyncSettings { CheckUpdates = isAllowed }, () => { });

        timer.IsEnabled.Should().Be(isAllowed);
        timer.Stop();
    });

    [Theory]
    [InlineData("2.1.0", "2.0.0", "2.1.0")]
    [InlineData("2.0.0", "2.1.0", "2.1.0")]
    [InlineData(null, "2.0.0", "2.0.0")]
    public void Newest_WhenAnOlderVersionIsFound_KeepsTheOneThatIsReady(string? ready, string found, string kept)
    {
        var asset = ready is null ? null : AssetOf(ready);

        AppUpdates.Newest(asset, AssetOf(found)).Version.ToString().Should().Be(kept);
    }

    [Fact]
    public void TryStart_WhenTheNewVersionCannotStart_WritesIt()
    {
        var file = Path.Combine(_place.FullName, "journal.log");
        using var journal = new JournalFile(file, maximumBytes: 65536, TimeProvider.System);

        AppUpdates.TryStart(() => throw new Win32Exception(5), journal.CreateLogger("Updates")).Should().BeFalse();

        File.ReadAllText(file).Should().Contain(nameof(Win32Exception));
    }

    public void Dispose() => _place.Delete(recursive: true);

    private static VelopackAsset AssetOf(string version) => new() { Version = SemanticVersion.Parse(version) };
}
