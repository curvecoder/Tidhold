using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Tests;

[Collection("Environment")]
public sealed class StateMoverTests : IDisposable
{
    private readonly DirectoryInfo _place = Directory.CreateTempSubdirectory("tidhold-sync-");
    private readonly SyncPlaces _places;

    public StateMoverTests()
    {
        _places = SyncPlaces.Of(Path.Combine(_place.FullName, "config"), Path.Combine(_place.FullName, "state"));
        Directory.CreateDirectory(_places.StateFolder("default"));
        Directory.CreateDirectory(_places.Configuration);
        File.WriteAllText(Path.Combine(_places.StateFolder("default"), "sync.db"), "known files");
        File.WriteAllText(_places.SettingsFile, """{ "TidholdSync": { "TrashDays": 7 } }""");
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Target => Path.Combine(_place.FullName, "elsewhere");

    [Fact]
    public async Task Move_WhenTheFolderIsEmpty_TakesTheStateAndKeepsTheOtherSettings()
    {
        var problem = await StateMover.MoveAsync(_places, Target, NullLogger.Instance, Token);

        problem.Should().BeNull();
        var settings = SettingsLoader.Load(_places);
        settings.TrashDays.Should().Be(7);
        var moved = _places.With(settings).StateFolder("default");
        moved.Should().Be(Path.Combine(Target, "default"));
        (await File.ReadAllTextAsync(Path.Combine(moved, "sync.db"), Token)).Should().Be("known files");
        Directory.Exists(_places.StateFolder("default")).Should().BeFalse();
    }

    [Fact]
    public async Task Move_WhenALinkIsOpen_ChangesNothing()
    {
        using var open = SyncSession.Reserve(_places.StateFolder("default"));

        var problem = await StateMover.MoveAsync(_places, Target, NullLogger.Instance, Token);

        problem.Should().Be(new LinkProblem(LinkProblemKind.InUse));
        SettingsLoader.Load(_places).StateFolder.Should().BeEmpty();
        File.Exists(Path.Combine(_places.StateFolder("default"), "sync.db")).Should().BeTrue();
    }

    [Fact]
    public async Task Move_WhenTheFolderHoldsFiles_RefusesIt()
    {
        Directory.CreateDirectory(Target);
        await File.WriteAllTextAsync(Path.Combine(Target, "mine.txt"), "mine", Token);

        (await StateMover.MoveAsync(_places, Target, NullLogger.Instance, Token)).Should().Be(new LinkProblem(LinkProblemKind.StateFolderNotEmpty, Target));
    }

    [Fact]
    public async Task Move_WhenTheFolderIsSynchronised_RefusesIt()
    {
        var files = Path.Combine(_place.FullName, "files");
        await new SyncProfile(new Uri("https://cloud.example.org/"), "ana", files, "PC").SaveAsync(_places.ProfileFile("default"), Token);

        (await StateMover.MoveAsync(_places, Path.Combine(files, "state"), NullLogger.Instance, Token)).Should().Be(new LinkProblem(LinkProblemKind.StateFolderSynchronised, Path.Combine(files, "state"), files));
    }

    [Fact]
    public async Task Move_WhenThePathIsRelative_RefusesIt() =>
        (await StateMover.MoveAsync(_places, "state", NullLogger.Instance, Token)).Should().Be(new LinkProblem(LinkProblemKind.StateFolderNotValid, "state"));

    [Fact]
    public async Task Move_WhenAnotherFolderIsBesideTheStates_LeavesItAlone()
    {
        var mine = Path.Combine(_places.Data, "Backup", "2025", "mine.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(mine) ?? string.Empty);
        await File.WriteAllTextAsync(mine, "mine", Token);

        (await StateMover.MoveAsync(_places, Target, NullLogger.Instance, Token)).Should().BeNull();

        (await File.ReadAllTextAsync(mine, Token)).Should().Be("mine");
        File.Exists(Path.Combine(Target, "default", "sync.db")).Should().BeTrue();
    }

    [Fact]
    public async Task Move_WhenTheUserPutAFileInTheState_LeavesItThere()
    {
        var mine = Path.Combine(_places.StateFolder("default"), "mine.txt");
        await File.WriteAllTextAsync(mine, "mine", Token);

        (await StateMover.MoveAsync(_places, Target, NullLogger.Instance, Token)).Should().BeNull();

        File.Exists(mine).Should().BeTrue();
        File.Exists(Path.Combine(_places.StateFolder("default"), "sync.db")).Should().BeFalse();
    }

    [Fact]
    public async Task Move_WhenTheTargetIsBelowTheOldPlace_KeepsTheState()
    {
        var target = Path.Combine(_places.Data, "new");

        (await StateMover.MoveAsync(_places, target, NullLogger.Instance, Token)).Should().BeNull();

        (await File.ReadAllTextAsync(Path.Combine(target, "default", "sync.db"), Token)).Should().Be("known files");
    }

    [Fact]
    public async Task Move_WhenStoppedOnTheWay_LeavesTheTargetFreeForAnotherTry()
    {
        using var stopped = new CancellationTokenSource();
        await stopped.CancelAsync();

        var move = () => StateMover.MoveAsync(_places, Target, NullLogger.Instance, stopped.Token);

        await move.Should().ThrowAsync<OperationCanceledException>();
        (await StateMover.MoveAsync(_places, Target, NullLogger.Instance, Token)).Should().BeNull();
    }

    [Fact]
    public async Task Move_WhenTheEnvironmentSetsTheFolder_RefusesIt()
    {
        const string Variable = "TidholdSync__StateFolder";
        Environment.SetEnvironmentVariable(Variable, _places.Data);
        try
        {
            (await StateMover.MoveAsync(_places, Target, NullLogger.Instance, Token)).Should().Be(new LinkProblem(LinkProblemKind.StateFolderFixed));
        }
        finally
        {
            Environment.SetEnvironmentVariable(Variable, null);
        }
    }

    [Fact]
    public void CreateOwnerOnlyFolder_OnWindows_InheritsNoRight()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Linux has rights of its own, tested elsewhere.");
            return;
        }

        var (made, empty) = (Path.Combine(_place.FullName, "made"), Directory.CreateDirectory(Target).FullName);

        PasswordStore.CreateOwnerOnlyFolder(made);
        PasswordStore.CreateOwnerOnlyFolder(empty);

        foreach (var folder in new[] { made, empty })
        {
            new DirectoryInfo(folder).GetAccessControl().AreAccessRulesProtected.Should().BeTrue();
        }
    }

    [Fact]
    public async Task Set_WhenTheFileHasCommentsAndAnotherCase_ChangesTheSameSetting()
    {
        await File.WriteAllTextAsync(_places.SettingsFile, """{ /* mine */ "tidholdsync": { "language": "en", "TrashDays": 7, } }""", Token);

        await UserSettings.SetAsync(_places.SettingsFile, nameof(SyncSettings.Language), "fr", Token);

        SettingsLoader.Load(_places).Should().BeEquivalentTo(new { Language = "fr", TrashDays = 7 });
    }

    public void Dispose() => _place.Delete(recursive: true);
}
