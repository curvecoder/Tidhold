using System.Text.Json;
using AwesomeAssertions;
using Tidhold.Sync.Cli;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Tests;

[Collection("Environment")]
public sealed class SettingsAndProfileTests
{
    private static readonly SyncPlaces Places = new(Path.Combine(Path.GetTempPath(), "tidhold-none", "config"), Path.Combine(Path.GetTempPath(), "tidhold-none", "data"));

    [Theory]
    [InlineData(nameof(SyncSettings.UpdateInterval))]
    [InlineData(nameof(SyncSettings.RefreshInterval))]
    public void FindProblem_WhenATimerIsTooLongForTheWindow_NamesTheSetting(string name)
    {
        var month = TimeSpan.FromDays(30);
        var settings = string.Equals(name, nameof(SyncSettings.UpdateInterval), StringComparison.Ordinal)
            ? new SyncSettings { UpdateInterval = month }
            : new SyncSettings { RefreshInterval = month };

        settings.FindProblem().Should().Contain(name);
    }

    [Fact]
    public async Task LoadAll_WhenARoundSavesItsLinkMeanwhile_NeverMissesIt()
    {
        var folder = Directory.CreateTempSubdirectory("tidhold-profiles-");
        try
        {
            var token = TestContext.Current.CancellationToken;
            var places = new SyncPlaces(Path.Combine(folder.FullName, "config"), Path.Combine(folder.FullName, "data"));
            var profile = new SyncProfile(new Uri("https://localhost/"), "ana", folder.FullName, "PC");
            await profile.SaveAsync(places.ProfileFile("main"), token);

            var saves = Task.Run(async () =>
            {
                for (var save = 0; save < 300; save++)
                {
                    await profile.SaveAsync(places.ProfileFile("main"), token);
                }
            }, token);
            var counts = new HashSet<int>();
            while (!saves.IsCompleted)
            {
                counts.Add((await SyncProfile.LoadAllAsync(places, token)).Count);
            }

            await saves;
            counts.Should().BeSubsetOf([1]);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void Load_WhenOnlyTheShippedFileIsThere_GivesTheDefaultsOfTheClass() => SettingsLoader.Load(Places).Should().Be(new SyncSettings());

    [Fact]
    public void ShippedFile_WhenComparedWithTheClass_ListsEverySetting()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, SettingsLoader.ShippedFile)));

        file.RootElement.GetProperty("TidholdSync").EnumerateObject().Select(setting => setting.Name)
            .Should().BeEquivalentTo(typeof(SyncSettings).GetProperties().Select(property => property.Name));
    }

    [Fact]
    public void FindProblem_WhenASettingIsOutOfRange_NamesIt() =>
        (new SyncSettings { MaximumDeletedPercent = 0 }).FindProblem().Should().Contain(nameof(SyncSettings.MaximumDeletedPercent));

    [Theory]
    [InlineData("cloud.example.org", "https://cloud.example.org/")]
    [InlineData("https://cloud.example.org/files/", "https://cloud.example.org/files/")]
    [InlineData("http://localhost:5000", "http://localhost:5000/")]
    [InlineData("http://cloud.example.org", null)]
    [InlineData("ftp://cloud.example.org", null)]
    [InlineData("https://ana:secret@cloud.example.org", null)]
    [InlineData("", null)]
    public void ReadServer_WhenGivenAnAddress_AcceptsOnlyWhatProtectsThePassword(string text, string? expected)
    {
        var (server, problem) = SyncProfile.ReadServer(text);

        server.Should().Be(expected is null ? null : new Uri(expected));
        (problem is null).Should().Be(expected is not null, "a refusal is explained");
    }

    [Fact]
    public void ReadFolder_WhenItIsWhereTheApplicationKeepsItsOwn_SaysSo()
    {
        var places = new SyncPlaces(Path.Combine(Path.GetTempPath(), "own-configuration"), Path.Combine(Path.GetTempPath(), "own-data"));

        KindOf(places.Configuration, places).Should().Be(LinkProblemKind.FolderIsOwn);
        KindOf(places.Profiles, places).Should().Be(LinkProblemKind.FolderIsOwn);
        KindOf(places.Data, places, isForFiles: true).Should().Be(LinkProblemKind.FolderIsOwn, "its files change all the time");
        KindOf(Path.GetTempPath(), places).Should().Be(LinkProblemKind.FolderTooWide);

        static LinkProblemKind? KindOf(string folder, SyncPlaces at, bool isForFiles = false) => SyncProfile.ReadFolder(folder, at, isForFiles).Problem?.Kind;
    }

    [Fact]
    public void ReadFolder_WhenTheFolderIsTooWide_RefusesIt()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] wide = [Path.GetPathRoot(home) ?? "/", home, Path.GetDirectoryName(home) ?? home, Places.Data, string.Empty];

        wide.Select(folder => SyncProfile.ReadFolder(folder, Places).Folder).Should().OnlyContain(folder => folder == null);
        SyncProfile.ReadFolder(Path.Combine(home, "Tidhold"), Places).Folder.Should().Be(Path.Combine(home, "Tidhold"));
    }

    [Fact]
    public void VolumeMount_WhenAskedAboutADiskAndAFolder_TellsThemApart()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Linux lists its mounted disks.");
            return;
        }

        var folder = Path.GetTempPath();

        Local.WindowsVolumeMount.IsAt(Path.GetPathRoot(folder) ?? "C:").Should().BeTrue();
        Local.WindowsVolumeMount.IsAt(folder).Should().BeFalse();
    }

    [Fact]
    public void Of_WhenThePlaceIsRelative_RefusesIt()
    {
        var places = () => SyncPlaces.Of("tidhold-sync", "tidhold-sync");

        places.Should().Throw<InvalidOperationException>().WithMessage($"*{SyncPlaces.HomeVariable}*");
    }

    [Theory]
    [InlineData("connect https://x ana folder", true)]
    [InlineData("connect https://x ana", false)]
    [InlineData("connect https://x ana folder --once", false)]
    [InlineData("run --once --agree-to-deletions 600 --name work", true)]
    [InlineData("run --once --put-back 600", true)]
    [InlineData("run --once --folder D:/Work --keep-unsynchronised 600", true)]
    [InlineData("run --once --put-back 600 --agree-to-deletions 600", false)]
    [InlineData("list --put-back 600", false)]
    [InlineData("run --put-back 600 --protected", true)]
    [InlineData("run --protected", false)]
    [InlineData("run --agree-to-deletions 600 --protected", false)]
    [InlineData("connect cloud.example.org ana D:/Work Work", true)]
    [InlineData("add D:/Home Home --without Keys --without a.txt", true)]
    [InlineData("list --without Keys", false)]
    [InlineData("run --once --agree-to-deletions", false)]
    [InlineData("run --agree-to-deletions all", false)]
    [InlineData("run --name ../x", false)]
    [InlineData("run --unknown", false)]
    [InlineData("disconnect", true)]
    [InlineData("disconnect --once", false)]
    [InlineData("run --folder D:/Pictures --agree-to-deletions 600", true)]
    [InlineData("add D:/Pictures Pictures", true)]
    [InlineData("add D:/Keys Keys --file base.kdbx --file other.kdbx", true)]
    [InlineData("add D:/Pictures", false)]
    [InlineData("list", true)]
    [InlineData("list --file x", false)]
    [InlineData("change D:/Pictures E:/Pictures", true)]
    [InlineData("change D:/Pictures E:/Pictures Album", true)]
    [InlineData("remove D:/Pictures", true)]
    [InlineData("leave-out D:/Pictures raw/2025", true)]
    [InlineData("take-back D:/Pictures raw/2025", true)]
    [InlineData("leave-out D:/Pictures", false)]
    [InlineData("leave-out D:/Pictures --files-like *.tmp --folders-like cache", true)]
    [InlineData("take-back D:/Pictures --folders-like cache", true)]
    [InlineData("leave-out D:/Pictures raw --trash-in-tidhold", true)]
    [InlineData("take-back D:/Pictures raw --trash-in-tidhold", false)]
    [InlineData("add D:/Pictures Pictures --files-like *.tmp", true)]
    [InlineData("list --files-like *.tmp", false)]
    [InlineData("run --folders-like cache", false)]
    [InlineData("", false)]
    public void Parse_WhenGivenArguments_AcceptsOnlyTheCommands(string line, bool expected) =>
        (SyncCommandLine.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)) is not null).Should().Be(expected);
}
