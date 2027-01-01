extern alias cli;

using AwesomeAssertions;
using cli::Tidhold.Sync.Cli;
using Microsoft.Extensions.Logging.Abstractions;
using Tidhold.Sync;
using Tidhold.Sync.Profiles;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>The commands of tidhold-sync, against the real server (ADR 0059).</summary>
public sealed class SyncCommandsTests : IDisposable
{
    private readonly DirectoryInfo _place = Directory.CreateTempSubdirectory("tidhold-sync-cli-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Folder => Path.Combine(_place.FullName, "files");

    private SyncPlaces Places => new(Path.Combine(_place.FullName, "config"), Path.Combine(_place.FullName, "data"));

    public void Dispose() => _place.Delete(recursive: true);

    [Fact]
    public async Task Commands_WhenAFolderIsLinked_SynchroniseItThenForgetIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("from the server.txt")).Dispose();
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        Directory.CreateDirectory(Folder);
        await File.WriteAllTextAsync(Path.Combine(Folder, "from here.txt"), "one", Token);

        var connected = await RunAsync(factory, password, "connect", "https://localhost", "ana", Folder);
        var ran = await RunAsync(factory, password, "run", "--once");
        var names = await ana.NamesAsync(string.Empty);
        var profiles = Directory.EnumerateFiles(_place.FullName, "*", SearchOption.AllDirectories).Where(file => !file.StartsWith(Folder, StringComparison.Ordinal)).ToList();
        var leaked = profiles.Where(file => File.ReadAllText(file).Contains(password, StringComparison.Ordinal)).ToList();
        var forgotten = await RunAsync(factory, password, "disconnect");
        var after = await RunAsync(factory, password, "run", "--once");

        connected.Should().Be((0, connected.Output));
        ran.Code.Should().Be(0, ran.Output);
        ran.Output.Should().Contain("Up to date.");
        names.Should().BeEquivalentTo("from here.txt", "from the server.txt");
        File.Exists(Path.Combine(Folder, "from the server.txt")).Should().BeTrue();
        leaked.Should().BeEmpty("the password is never written as it is");
        forgotten.Code.Should().Be(0);
        after.Code.Should().Be(1);
        File.Exists(Path.Combine(Folder, "from here.txt")).Should().BeTrue();
    }

    [Fact]
    public async Task Commands_WhenAFolderIsAdded_SynchroniseBothAndLeaveOutWhatIsAsked()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var pictures = Path.Combine(_place.FullName, "pictures");
        Directory.CreateDirectory(Path.Combine(pictures, "raw"));
        await File.WriteAllTextAsync(Path.Combine(pictures, "a.jpg"), "one", Token);
        await File.WriteAllTextAsync(Path.Combine(pictures, "raw", "b.jpg"), "two", Token);
        await RunAsync(factory, password, "connect", "https://localhost", "ana", Folder);

        var added = await RunAsync(factory, password, "add", pictures, "Pictures");
        var left = await RunAsync(factory, password, "leave-out", pictures, "raw");
        await File.WriteAllTextAsync(Path.Combine(pictures, "c.tmp"), "three", Token);
        var filtered = await RunAsync(factory, password, "leave-out", pictures, "--files-like", "*.tmp");
        var notPattern = await RunAsync(factory, password, "leave-out", pictures, "--folders-like", "../x");
        var notThere = await RunAsync(factory, password, "take-back", pictures, "--folders-like", "*.tmp");
        var listed = await RunAsync(factory, password, "list");
        var refused = await RunAsync(factory, password, "run", "--once", "--agree-to-deletions", "5");
        var ran = await RunAsync(factory, password, "run", "--once");
        var removed = await RunAsync(factory, password, "remove", pictures);
        var unknown = await RunAsync(factory, password, "remove", pictures);

        added.Code.Should().Be(0, added.Output);
        left.Code.Should().Be(0, left.Output);
        filtered.Code.Should().Be(0, filtered.Output);
        notPattern.Code.Should().Be(1);
        notThere.Code.Should().Be(1, "the filter is about files");
        listed.Output.Should().Contain("without files like *.tmp");
        listed.Output.Should().Contain($"{pictures} = Pictures").And.Contain("without raw").And.Contain("= all the files");
        refused.Should().Be((1, refused.Output), "the number was announced for one folder only");
        ran.Code.Should().Be(0, ran.Output);
        ran.Output.Should().Contain($"{pictures}: Up to date.");
        (await ana.NamesAsync("Pictures")).Should().Equal("a.jpg");
        removed.Code.Should().Be(0, removed.Output);
        unknown.Code.Should().Be(1);
        File.Exists(Path.Combine(pictures, "a.jpg")).Should().BeTrue();
    }

    [Fact]
    public async Task Commands_WhenAFolderIsSharedByAnother_ListItAndSynchroniseIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Team");
        (await ana.UploadAsync("Team/plan.txt")).Dispose();
        var share = await ana.ShareAsync("Team");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).EnsureSuccessStatusCode();
        var password = (await CreateAppPasswordAsync(bob, "PC")).Password;
        var team = Path.Combine(_place.FullName, "team");
        await RunAsync(factory, password, "connect", "https://localhost", "bob", Folder);

        var shares = await RunAsync(factory, password, "shares");
        var unknown = await RunAsync(factory, password, "add", team, "/", "--share", "Other (ana)");
        var added = await RunAsync(factory, password, "add", team, "/", "--share", "Team (ana)");
        var ran = await RunAsync(factory, password, "run", "--once");
        var listed = await RunAsync(factory, password, "list");

        shares.Should().Be((0, $"Team (ana), read only = {share}{Environment.NewLine}"));
        unknown.Code.Should().Be(1);
        unknown.Output.Should().Contain("tidhold-sync shares");
        added.Code.Should().Be(0, added.Output);
        ran.Code.Should().Be(0, ran.Output);
        File.Exists(Path.Combine(team, "plan.txt")).Should().BeTrue();
        File.Exists(Path.Combine(Folder, "Team", "plan.txt")).Should().BeFalse();
        listed.Output.Should().Contain($"{team} = all the files of Team (ana)");
    }

    [Fact]
    public async Task Run_WhenOneFolderCannotOpen_EndsInsteadOfHidingIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await RunAsync(factory, password, "connect", "https://localhost", "ana", Folder);
        await RunAsync(factory, password, "add", Path.Combine(_place.FullName, "pictures"), "Pictures");
        var added = (await SyncProfile.LoadAllAsync(Places, Token)).Single(link => link.Profile.Main.Length > 0).Name;
        await File.WriteAllTextAsync(Path.Combine(Places.StateFolder(added), "sync.db"), new string('x', 8192), Token);

        var ran = await RunAsync(factory, password, "run").WaitAsync(TimeSpan.FromSeconds(30), Token);

        ran.Code.Should().Be(1, "the system starts the program again only when it ends");
    }

    [Fact]
    public async Task Connect_WhenThePasswordIsWrong_LinksNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var refused = await RunAsync(factory, "wrong", "connect", "https://localhost", "ana", Folder);

        refused.Code.Should().Be(1);
        File.Exists(Places.ProfileFile("main")).Should().BeFalse();
    }

    [Fact]
    public async Task Password_WhenTheOldOneIsRevoked_TakesTheNewOneAndGoesOn()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var old = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var next = (await CreateAppPasswordAsync(ana, "PC2")).Password;
        await RunAsync(factory, old, "connect", "https://localhost", "ana", Folder);

        var wrong = await RunAsync(factory, "not-a-password", "password");
        var changed = await RunAsync(factory, next, "password");
        var ran = await RunAsync(factory, "unused", "run", "--once");

        wrong.Code.Should().Be(1);
        changed.Code.Should().Be(0, changed.Output);
        ran.Output.Should().Contain("Up to date.");
    }

    [Fact]
    public async Task Remove_WhenItIsTheFirstFolder_RunsTheOthers()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var pictures = Path.Combine(_place.FullName, "pictures");
        await RunAsync(factory, password, "connect", "https://localhost", "ana", Folder);
        await RunAsync(factory, password, "add", pictures, "Pictures");
        await File.WriteAllTextAsync(Path.Combine(pictures, "a.jpg"), "one", Token);

        var removed = await RunAsync(factory, password, "remove", Folder);
        var ran = await RunAsync(factory, password, "run", "--once");
        var listed = await RunAsync(factory, password, "list");
        var last = await RunAsync(factory, password, "remove", pictures);
        var forgotten = await RunAsync(factory, password, "disconnect");

        new[] { removed.Code, ran.Code, listed.Code, last.Code, forgotten.Code }.Should().Equal(0, 0, 0, 1, 0);
        (await ana.NamesAsync("Pictures")).Should().Equal("a.jpg");
        listed.Output.Should().Contain(pictures).And.NotContain(Folder);
        last.Output.Should().Contain("tidhold-sync disconnect");
    }

    [Fact]
    public async Task Run_WhenManyFilesAreGone_PrintsCommandsForThisLinkOnTheirOwnLines()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await RunAsync(factory, password, "connect", "https://localhost", "ana", Folder, "--name", "work");
        await RunAsync(factory, password, "add", Path.Combine(_place.FullName, "pictures"), "Pictures", "--name", "work");
        Directory.CreateDirectory(Path.Combine(Folder, "Album"));
        foreach (var number in Enumerable.Range(0, 12))
        {
            await File.WriteAllTextAsync(Path.Combine(Folder, "Album", $"{number}.txt"), $"content {number}", Token);
        }

        await RunAsync(factory, password, "run", "--once", "--name", "work", "--folder", Folder);
        Directory.Delete(Path.Combine(Folder, "Album"), recursive: true);

        var asked = await RunAsync(factory, password, "run", "--once", "--name", "work", "--folder", Folder);

        asked.Output.Split(Environment.NewLine).Should().Contain($"To send or download them again: tidhold-sync run --once --name \"work\" --folder \"{Folder}\" --put-back 13");
        asked.Output.Should().Contain("13 files or folders are gone from this computer and still in Tidhold: Album.").And.NotContain("??");
    }

    [Fact]
    public async Task Connect_WhenTidholdIsRight_AsksAboutWhatIsOnlyHereAndTakesTheAnswer()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("notes.txt")).Dispose();
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        Directory.CreateDirectory(Folder);
        await File.WriteAllTextAsync(Path.Combine(Folder, "notes.txt"), "an older version", Token);
        await File.WriteAllTextAsync(Path.Combine(Folder, "mine.txt"), "mine", Token);

        await RunAsync(factory, password, "connect", "https://localhost", "ana", Folder, "--tidhold-is-right");
        var asked = await RunAsync(factory, password, "run", "--once");
        await RunAsync(factory, password, "run", "--once", "--agree-to-deletions", "1", "--only-here");

        asked.Output.Should().Contain("1 files are only on this computer: mine.txt")
            .And.Contain("--agree-to-deletions 1 --only-here").And.Contain("--put-back 1 --only-here").And.Contain("--keep-unsynchronised 1 --only-here");
        Directory.EnumerateFiles(Folder).Select(Path.GetFileName).Should().Equal("notes.txt");
        (await File.ReadAllTextAsync(Path.Combine(Folder, "notes.txt"), Token)).Should().NotBe("an older version");
        (await ana.NamesAsync(string.Empty)).Should().Equal("notes.txt");
    }

    [Theory]
    [InlineData("run", "--once", "--only-here")]
    [InlineData("run", "--once", "--tidhold-is-right")]
    [InlineData("list", "--only-here")]
    public void Parse_WhenAMarkGoesWithNothing_RefusesTheCommand(params string[] arguments) => SyncCommandLine.Parse(arguments).Should().BeNull();

    private async Task<(int Code, string Output)> RunAsync(TidholdServerFactory factory, string password, params string[] arguments)
    {
        var output = new StringWriter();
        await using (output)
        {
            var commands = new SyncCommands(Places, new SyncSettings { SettleTime = TimeSpan.Zero }, _ => factory.Server.CreateHandler(), () => password, output, TimeProvider.System, NullLoggerFactory.Instance);
            var command = SyncCommandLine.Parse(arguments);
            command.Should().NotBeNull();
            return (await commands.RunAsync(command ?? throw new InvalidOperationException("Checked above."), Token), output.ToString());
        }
    }
}
