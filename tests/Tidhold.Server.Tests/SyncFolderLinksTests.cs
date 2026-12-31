using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Tidhold.Sync;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>Several folders of one computer, against the real server (ADR 0061).</summary>
public sealed class SyncFolderLinksTests : IDisposable
{
    private readonly DirectoryInfo _place = Directory.CreateTempSubdirectory("tidhold-sync-folders-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private SyncPlaces Places => new(PathOf("config"), PathOf("data"));

    public void Dispose() => _place.Delete(recursive: true);

    [Fact]
    public async Task Add_WhenAFolderIsAdded_SynchronisesItApartFromTheMainOne()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("main/a.txt", "one");
        Write("pictures/b.txt", "two");

        var added = await AddAsync(linker, "pictures", "Family/Pictures");
        await RunAsync(linker, "main");
        await RunAsync(linker, added);
        await RunAsync(linker, "main");

        (await ana.NamesAsync(string.Empty)).Should().BeEquivalentTo("a.txt", "Family");
        (await ana.NamesAsync("Family/Pictures")).Should().Equal("b.txt");
        File.Exists(PathOf("main/Family/Pictures/b.txt")).Should().BeFalse("it has a place of its own");
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public async Task Add_WhenTheFolderHoldsAnotherVersion_KeepsWhatTheUserChose(bool isTidholdRight, int versions)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        await ana.CreateFolderAsync("Notes");
        (await ana.UploadAsync("Notes/a.txt")).Dispose();
        Write("notes/a.txt", "an older version");

        var pair = new FolderPair(PathOf("notes"), "Notes", []) { First = isTidholdRight ? FirstComparison.ServerIsRight : FirstComparison.KeepsBoth };
        var (name, _) = await linker.AddAsync("main", pair, Token);
        await RunAsync(linker, name ?? string.Empty);

        Directory.EnumerateFiles(PathOf("notes")).Should().HaveCount(versions);
        (await File.ReadAllTextAsync(PathOf("notes/a.txt"), Token)).Should().NotBe("an older version");
    }

    [Fact]
    public async Task Add_WhenTheFoldersMeetAnotherLink_RefusesThem()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        await AddAsync(linker, "pictures", "Pictures");

        (await ProblemAsync(linker, "other", "pictures")).Should().Be(LinkProblemKind.RemoteFolderShared);
        (await ProblemAsync(linker, "other", "Pictures/2026")).Should().Be(LinkProblemKind.RemoteFolderShared);
        (await ProblemAsync(linker, "pictures", "Other")).Should().Be(LinkProblemKind.FolderShared);
        (await ProblemAsync(linker, "main", "Other")).Should().Be(LinkProblemKind.FolderShared);
        (await ProblemAsync(linker, "other", string.Empty)).Should().Be(LinkProblemKind.RemoteFolderNotValid);
        (await ProblemAsync(linker, "other", "../x")).Should().Be(LinkProblemKind.RemoteFolderNotValid);
        (await linker.LoadAddedAsync("main", Token)).Should().ContainSingle();
    }

    [Fact]
    public async Task Add_WhenAFileHasTheNameOfTheFolder_LinksNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("Pictures")).Dispose();
        var linker = await ConnectAsync(factory, ana);

        (await ProblemAsync(linker, "pictures", "Pictures")).Should().Be(LinkProblemKind.RemoteFolderIsFile);

        (await linker.LoadAddedAsync("main", Token)).Should().BeEmpty();
    }

    [Fact]
    public async Task Add_WhenOnlyOneFileIsAsked_LeavesTheRestOfItsFolder()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("keys/base.kdbx", "secrets");
        Write("keys/private.txt", "stays here");

        var added = await AddAsync(linker, "keys", "Keys", "base.kdbx");
        await RunAsync(linker, added);
        await RunAsync(linker, "main");

        (await ana.NamesAsync("Keys")).Should().Equal("base.kdbx");
        File.Exists(PathOf("main/Keys/base.kdbx")).Should().BeFalse();
        (await ProblemAsync(linker, "keys/below", "Below")).Should().BeNull("the link of a file does not hold what is below its folder");
    }

    [Fact]
    public async Task Add_WhenTheFilesAreOnlyInTidhold_BringsWhatIsAsked()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Album");
        await ana.CreateFolderAsync("Album/raw");
        foreach (var path in new[] { "Album/a.jpg", "Album/raw/b.jpg", "base.kdbx", "other.txt" })
        {
            (await ana.UploadAsync(path)).Dispose();
        }

        var linker = await ConnectAsync(factory, ana);
        var pair = new FolderPair(PathOf("album"), "Album", []) { Excluded = ["raw"] };
        var (album, problem) = await linker.AddAsync("main", pair, Token);
        var keys = await AddAsync(linker, "keys", string.Empty, "base.kdbx");
        await RunAsync(linker, album ?? string.Empty);
        await RunAsync(linker, keys);
        await RunAsync(linker, "main");

        problem.Should().BeNull();
        File.Exists(PathOf("album/a.jpg")).Should().BeTrue();
        Directory.Exists(PathOf("album/raw")).Should().BeFalse("it was left out from the start");
        Directory.GetFiles(PathOf("keys")).Select(Path.GetFileName).Should().Equal("base.kdbx");
        Directory.GetFiles(PathOf("main")).Select(Path.GetFileName).Should().Equal("other.txt");
    }

    [Fact]
    public async Task Remove_WhenALinkIsForgotten_KeepsTheFilesAndDownloadsNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("pictures/b.txt", "two");
        var added = await AddAsync(linker, "pictures", "Pictures");
        await RunAsync(linker, added);

        (await linker.RemoveAsync(added, Token)).Problem.Should().BeNull();
        await RunAsync(linker, "main");

        File.Exists(PathOf("pictures/b.txt")).Should().BeTrue();
        (await ana.NamesAsync("Pictures")).Should().Equal("b.txt");
        Directory.Exists(PathOf("main/Pictures")).Should().BeFalse();
        (await linker.LoadAddedAsync("main", Token)).Should().BeEmpty();
    }

    [Fact]
    public async Task Change_WhenTheFolderWasMoved_GoesOnWithoutSendingAnythingAgain()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("main/a.txt", "one");
        await RunAsync(linker, "main");
        Directory.Move(PathOf("main"), PathOf("elsewhere"));

        (await linker.ChangeAsync("main", new FolderPair(PathOf("elsewhere"), string.Empty, []), Token)).Should().BeNull();
        File.Delete(PathOf("elsewhere/a.txt"));
        Write("elsewhere/c.txt", "three");
        await RunAsync(linker, "main");

        (await ana.NamesAsync(string.Empty)).Should().Equal(["c.txt"], "the deletion is still understood after the move");
    }

    [Fact]
    public async Task Change_WhenTheLinkGoesToAnotherFolder_DeletesNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("pictures/b.txt", "two");
        var added = await AddAsync(linker, "pictures", "Pictures");
        await RunAsync(linker, added);
        await ana.CreateFolderAsync("Album");

        (await linker.ChangeAsync(added, new FolderPair(PathOf("pictures"), "Album", []), Token)).Should().BeNull();
        await RunAsync(linker, added);

        File.Exists(PathOf("pictures/b.txt")).Should().BeTrue();
        (await ana.NamesAsync("Pictures")).Should().Equal("b.txt");
        (await ana.NamesAsync("Album")).Should().Equal("b.txt");
    }

    [Fact]
    public async Task Change_WhenTheLinkGoesToAnotherFolder_StillLeavesOutWhatWas()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("pictures/b.txt", "two");
        Write("pictures/private/c.txt", "stays here");
        var (added, _) = await linker.AddAsync("main", new FolderPair(PathOf("pictures"), "Pictures", []) { Excluded = ["private"] }, Token);

        (await linker.ChangeAsync(added ?? string.Empty, new FolderPair(PathOf("pictures"), "Album", []), Token)).Should().BeNull();
        await RunAsync(linker, added ?? string.Empty);

        (await ana.NamesAsync("Album")).Should().Equal("b.txt");
    }

    [Fact]
    public async Task Change_WhenTheMoveLeftAFileBehind_BringsItBackRatherThanDelete()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("main/a.txt", "one");
        Write("main/b.txt", "two");
        await RunAsync(linker, "main");
        Directory.Move(PathOf("main"), PathOf("elsewhere"));
        File.Delete(PathOf("elsewhere/b.txt"));

        (await linker.ChangeAsync("main", new FolderPair(PathOf("elsewhere"), string.Empty, []), Token)).Should().BeNull();
        await RunAsync(linker, "main");

        (await ana.NamesAsync(string.Empty)).Should().BeEquivalentTo("a.txt", "b.txt");
        File.Exists(PathOf("elsewhere/b.txt")).Should().BeTrue();
    }

    [Fact]
    public async Task Exclude_WhenItIsTakenBackBeforeARound_DeletesNothingInTidhold()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("main/a.txt", "one");
        Write("main/Photos/b.txt", "two");
        await RunAsync(linker, "main");

        await linker.ExcludeAsync("main", ["Photos"], [], Token);
        Directory.Delete(PathOf("main/Photos"), recursive: true);
        await linker.ExcludeAsync("main", [], ["Photos"], Token);
        await RunAsync(linker, "main");

        (await ana.NamesAsync("Photos")).Should().Equal("b.txt");
        File.Exists(PathOf("main/Photos/b.txt")).Should().BeTrue();
    }

    [Fact]
    public async Task TrashLeftOut_WhenAFilterWasAdded_EmptiesTidholdAndKeepsTheComputer()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        string[] all = ["a.txt", "b.log", "cache/c.bin", "work/cache/d.bin", "work/e.txt"];
        foreach (var path in all)
        {
            Write($"main/{path}", path);
        }

        await RunAsync(linker, "main");
        var (_, found) = await linker.ExcludeAndFindAsync("main", [], [], new FilterChange([new ExclusionFilter(IsFolder: false, "*.log"), new ExclusionFilter(IsFolder: true, "cache")], []), Token);
        (await ana.UploadAsync("cache/new.bin")).EnsureSuccessStatusCode();
        using var changed = await ana.Api.SendContentAsync(HttpMethod.Put, "/api/files/content?path=b.log&overwrite=true", new StringContent("changed"), Token);
        changed.EnsureSuccessStatusCode();

        var elsewhere = await linker.TrashLeftOutAsync("main", found with { Link = found.Link is { } link ? link with { RemoteFolder = "Other" } : null }, _ => { }, Token);
        var kept = await linker.TrashLeftOutAsync("main", found, _ => { }, Token);
        await RunAsync(linker, "main");

        found.Files.Should().Be(3);
        elsewhere.Should().Be(3, "the paths would be about another folder");
        kept.Should().Be(1, "b.log changed in Tidhold since it was found");
        (await ana.NamesAsync(string.Empty)).Should().BeEquivalentTo("a.txt", "b.log", "cache", "work");
        (await ana.NamesAsync("cache")).Should().Equal(["new.bin"], "nobody was told of it");
        (await ana.NamesAsync("work")).Should().Equal("e.txt");
        all.Should().OnlyContain(path => File.Exists(PathOf($"main/{path}")));
    }

    [Fact]
    public async Task Exclude_WhenAFilterIsTakenBackBeforeARound_DeletesNothingInTidhold()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("main/a.txt", "one");
        Write("main/b.log", "two");
        await RunAsync(linker, "main");

        await linker.ExcludeAsync("main", [], [], Token, new FilterChange([new ExclusionFilter(IsFolder: false, "*.log")], []));
        File.Delete(PathOf("main/b.log"));
        Write("main/c.log", "three");
        await RunAsync(linker, "main");
        var filtered = await ana.NamesAsync(string.Empty);
        await linker.ExcludeAsync("main", ["Other"], [], Token);
        var kept = (await linker.LoadAsync("main", Token))?.Filters;
        await linker.ExcludeAsync("main", [], [], Token, new FilterChange([], [new ExclusionFilter(IsFolder: false, "*.LOG")]));
        await RunAsync(linker, "main");

        filtered.Should().BeEquivalentTo("a.txt", "b.log");
        kept.Should().ContainSingle("another choice keeps the filters").Which.Pattern.Should().Be("*.log");
        (await ana.NamesAsync(string.Empty)).Should().BeEquivalentTo("a.txt", "b.log", "c.log");
        File.Exists(PathOf("main/b.log")).Should().BeTrue();
    }

    [Fact]
    public async Task Change_WhenTheMainCopyWasDeletedBeforeItsRound_DeletesNothingInTidhold()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("main/a.txt", "one");
        Write("main/Photos/b.txt", "two");
        await RunAsync(linker, "main");

        var added = await AddAsync(linker, "pictures", "Photos");
        Directory.Delete(PathOf("main/Photos"), recursive: true);
        (await linker.ChangeAsync(added, new FolderPair(PathOf("pictures"), "Album", []), Token)).Should().BeNull();
        await RunAsync(linker, "main");

        (await ana.NamesAsync("Photos")).Should().Equal("b.txt");
        Directory.Exists(PathOf("main/Photos")).Should().BeFalse("the main link goes on leaving it out, as after a removal");
    }

    [Fact]
    public async Task Add_WhenTheFolderIsWrittenInAnotherCase_TakesTheOneThatExists()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Pictures");
        var linker = await ConnectAsync(factory, ana);
        await RunAsync(linker, "main");

        var added = await AddAsync(linker, "pictures", "pictures/2026");

        ((await linker.LoadAsync(added, Token))?.RemoteFolder).Should().Be("Pictures/2026");
        (await ana.NamesAsync(string.Empty)).Should().Equal("Pictures");
    }

    [Fact]
    public async Task Remove_WhenTheFolderHeldOneFollowedFile_AllowsAFolderBelowIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        var added = await AddAsync(linker, "keys", "Keys", "base.kdbx");

        (await linker.RemoveAsync(added, Token)).Problem.Should().BeNull();

        (await ProblemAsync(linker, "keys/below", "Below")).Should().BeNull();
    }

    [Fact]
    public async Task Run_WhenAFolderAboveALeftOutOneIsRenamed_KeepsTheChoiceForTheNextStart()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("main/Docs/a.txt", "one");
        Write("main/Docs/Private/b.txt", "stays here");
        await linker.ExcludeAsync("main", ["Docs/Private"], [], Token);
        await RunAsync(linker, "main");
        Directory.Move(PathOf("main/Docs"), PathOf("main/Papers"));

        await RunAsync(linker, "main");
        await RunAsync(linker, "main");

        ((await linker.LoadAsync("main", Token))?.ExcludedFolders).Should().BeEquivalentTo("Docs/Private", "Papers/Private");
        (await ana.NamesAsync("Papers")).Should().Equal("a.txt");
    }

    [Fact]
    public async Task Add_WhenTheNameOfTheFileIsAFolder_RefusesIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Directory.CreateDirectory(PathOf("keys/sub"));

        var (_, problem) = await linker.AddAsync("main", new FolderPair(PathOf("keys"), "Keys", ["sub"]), Token);

        (problem?.Kind).Should().Be(LinkProblemKind.FileNotValid);
    }

    [Fact]
    public async Task Exclude_WhenTheLinkIsOpen_ChangesNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        var (session, _) = await linker.OpenAsync("main", _ => { }, Token);
        using var open = session;

        ((await linker.ExcludeAsync("main", ["Photos"], [], Token))?.Kind).Should().Be(LinkProblemKind.InUse);

        ((await linker.LoadAsync("main", Token))?.ExcludedFolders).Should().BeEmpty();
    }

    [Fact]
    public async Task Run_WhenTheFolderIsDeletedOnTheServer_StopsAndKeepsTheFiles()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("pictures/b.txt", "two");
        var added = await AddAsync(linker, "pictures", "Pictures");
        await RunAsync(linker, added);
        using (var deleted = await ana.DeleteAsync("Pictures"))
        {
            deleted.EnsureSuccessStatusCode();
        }

        var status = await RunAsync(linker, added);

        status.State.Should().Be(SyncState.FolderGone);
        File.Exists(PathOf("pictures/b.txt")).Should().BeTrue();
    }

    [Fact]
    public async Task Change_WhenTheMainFolderGoesWithOneFolder_LeavesTheRestOfTidhold()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("main/a.txt", "one");
        (await linker.ChangeAsync("main", new FolderPair(PathOf("main"), "Work", []), Token)).Should().BeNull();
        await RunAsync(linker, "main");
        await ana.CreateFolderAsync("Private");
        var added = await AddAsync(linker, "pictures", "Work/Pictures");
        Write("pictures/b.txt", "two");
        await RunAsync(linker, added);

        await RunAsync(linker, "main");

        (await ana.NamesAsync("Work")).Should().BeEquivalentTo("a.txt", "Pictures");
        Directory.Exists(PathOf("main/Private")).Should().BeFalse("only one folder is followed");
        Directory.Exists(PathOf("main/Pictures")).Should().BeFalse("another link has it");
    }

    [Fact]
    public async Task Change_WhenTheMainFolderGoesElsewhere_SendsNothingOfTheOtherLinks()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        await AddAsync(linker, "pictures", "Pictures");
        await AddAsync(linker, "keys", string.Empty, "base.kdbx");
        Write("main/a.txt", "one");
        Write("main/Pictures/old.jpg", "an old copy");
        Write("main/base.kdbx", "an old copy");

        (await linker.ChangeAsync("main", new FolderPair(PathOf("main"), "Work", []), Token)).Should().BeNull();
        await RunAsync(linker, "main");

        (await ana.NamesAsync("Work")).Should().Equal("a.txt");
    }

    [Fact]
    public async Task Change_WhenTheMainFolderFollowsEverythingAgain_SendsNothingOfTheOtherLinks()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana, remoteFolder: "Work");
        await AddAsync(linker, "pictures", "Work/Pictures");
        Write("main/Pictures/old.jpg", "an old copy");

        (await linker.ChangeAsync("main", new FolderPair(PathOf("main"), string.Empty, []), Token)).Should().BeNull();
        await RunAsync(linker, "main");

        (await ana.NamesAsync(string.Empty)).Should().Equal("Work");
    }

    [Fact]
    public async Task Change_WhenTheMainFolderFollowsEverythingAgain_DeletesNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana, remoteFolder: "Work");
        Write("main/a.txt", "one");
        await RunAsync(linker, "main");

        (await linker.ChangeAsync("main", new FolderPair(PathOf("main"), string.Empty, []), Token)).Should().BeNull();
        await RunAsync(linker, "main");
        await RunAsync(linker, "main");

        (await ana.NamesAsync(string.Empty)).Should().BeEquivalentTo("a.txt", "Work");
        File.Exists(PathOf("main/a.txt")).Should().BeTrue();
        File.Exists(PathOf("main/Work/a.txt")).Should().BeTrue();
    }

    [Fact]
    public async Task Change_WhenAnAddedFolderHoldsTheOneOfTheMainLink_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        await AddAsync(linker, "pictures", "Pictures");

        (await linker.ChangeAsync("main", new FolderPair(PathOf("main"), "Pictures/2026", []), Token)).Should().BeEquivalentTo(new { Kind = LinkProblemKind.RemoteFolderShared });
        (await linker.ChangeAsync("main", new FolderPair(PathOf("main"), "Work/Now", []), Token)).Should().BeNull();
        (await ProblemAsync(linker, "other", "Work")).Should().Be(LinkProblemKind.RemoteFolderShared);
    }

    [Fact]
    public async Task Add_WhenTheFolderHoldsAnotherLink_LeavesItToThatOne()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("home/keys/base.kdbx", "secrets");
        Write("home/keys/readme.txt", "two");
        Write("home/a.txt", "one");
        var keys = await AddAsync(linker, "home/keys", "Keys", "base.kdbx");
        await RunAsync(linker, keys);

        var home = await AddAsync(linker, "home", "Home");
        await RunAsync(linker, home);

        (await ana.NamesAsync("Home")).Should().BeEquivalentTo("a.txt", "keys");
        (await ana.NamesAsync("Home/keys")).Should().Equal(["readme.txt"], "the file has a link of its own");
        (await ana.NamesAsync("Keys")).Should().Equal("base.kdbx");
        await linker.RemoveAsync(keys, Token);
        await RunAsync(linker, home);
        (await ana.NamesAsync("Home/keys")).Should().Equal(["readme.txt"], "a file that was private is not sent because its link is gone");
    }

    [Fact]
    public async Task Add_WhenTheFolderIsInsideALinkedOne_IsTakenFromIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("main/sub/a.txt", "one");
        await RunAsync(linker, "main");

        var sub = await AddAsync(linker, "main/sub", "Other");
        await RunAsync(linker, sub);
        File.Delete(PathOf("main/sub/a.txt"));
        await RunAsync(linker, "main");

        (await ana.NamesAsync("sub")).Should().Equal(["a.txt"], "the main link no longer looks there");
        (await ana.NamesAsync("Other")).Should().Equal("a.txt");
    }

    [Fact]
    public async Task Add_WhenPartsAreLeftOutFromTheStart_NeverSendsThem()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("home/a.txt", "one");
        Write("home/keys/base.kdbx", "secrets");

        var (home, _) = await linker.AddAsync("main", new FolderPair(PathOf("home"), "Home", []) { Excluded = ["keys/base.kdbx"] }, Token);
        await RunAsync(linker, home ?? string.Empty);

        (await ana.NamesAsync("Home")).Should().BeEquivalentTo("a.txt", "keys");
        (await ana.NamesAsync("Home/keys")).Should().BeEmpty();
    }

    [Fact]
    public async Task Browse_WhenAFolderIsRead_TellsWhatTheServerHolds()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Été & co");
        await ana.CreateFolderAsync("Été & co/100 % #1");
        (await ana.UploadAsync("a+b.txt")).Dispose();
        var linker = await ConnectAsync(factory, ana, remoteFolder: "Work");

        (await linker.BrowseAsync("main", string.Empty, share: null, Token)).Select(entry => (entry.Path, entry.IsFolder)).Should().BeEquivalentTo([("Été & co", true), ("Work", true), ("a+b.txt", false)]);
        (await linker.BrowseAsync("main", "Été & co", share: null, Token)).Select(entry => entry.Path).Should().Equal("Été & co/100 % #1");
        (await linker.BrowseAsync("main", "Gone", share: null, Token)).Should().BeEmpty();
    }

    [Fact]
    public async Task Disconnect_WhenFoldersWereAdded_ForgetsThemToo()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        await AddAsync(linker, "pictures", "Pictures");

        (await linker.DisconnectAsync("main", Token)).Problem.Should().BeNull();

        (await SyncProfile.LoadAllAsync(Places, Token)).Should().BeEmpty();
        Directory.Exists(PathOf("pictures")).Should().BeTrue();
    }

    [Fact]
    public async Task Remove_WhenItIsTheMainFolder_LeavesTheOthersAndTheAccount()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        var pictures = await AddAsync(linker, "pictures", "Pictures");
        Write("main/a.txt", "one");
        await RunAsync(linker, "main");

        (await linker.RemoveAsync("main", Token)).Problem.Should().BeNull();
        File.Delete(PathOf("main/a.txt"));
        Write("pictures/b.jpg", "two");
        await RunAsync(linker, pictures);
        var notes = await AddAsync(linker, "main", "Notes");
        Write("main/c.txt", "three");
        await RunAsync(linker, notes);

        (await ana.NamesAsync(string.Empty)).Should().BeEquivalentTo(["a.txt", "Pictures", "Notes"], "what the main folder held stays in Tidhold");
        (await ana.NamesAsync("Pictures")).Should().Equal("b.jpg");
        (await ana.NamesAsync("Notes")).Should().Equal(["c.txt"], "the freed folder may be linked again");
        (await linker.LoadAddedAsync("main", Token)).Should().HaveCount(2);
    }

    [Fact]
    public async Task Remove_WhenTheMainFolderIsInsideAnotherOne_DoesNotSendItsFiles()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("main/secret.txt", "one");
        Directory.CreateDirectory(PathOf("other"));
        await linker.ChangeAsync("main", new FolderPair(PathOf("home/main"), "Work", []), Token);
        Write("home/main/secret.txt", "one");
        Write("home/a.txt", "two");
        var home = await AddAsync(linker, "home", "Home");

        (await linker.RemoveAsync("main", Token)).Problem.Should().BeNull();
        await RunAsync(linker, home);

        (await ana.NamesAsync("Home")).Should().Equal("a.txt");
    }

    [Fact]
    public async Task Remove_WhenOnlyOneFolderIsLeft_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);

        (await linker.RemoveAsync("main", Token)).Problem.Should().BeEquivalentTo(new { Kind = LinkProblemKind.LastFolder });
        var added = await AddAsync(linker, "pictures", "Pictures");
        await linker.RemoveAsync("main", Token);
        (await linker.RemoveAsync(added, Token)).Problem.Should().BeEquivalentTo(new { Kind = LinkProblemKind.LastFolder });
        (await linker.LoadAddedAsync("main", Token)).Should().ContainSingle();
    }

    [Fact]
    public async Task ChangePassword_WhenTheMainFolderWasRemoved_ReachesTheOthers()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        var pictures = await AddAsync(linker, "pictures", "Pictures");
        await linker.RemoveAsync("main", Token);
        var current = await CreateAppPasswordAsync(ana, "New");
        await linker.ChangePasswordAsync("main", current.Password, Token);
        await RevokeAllButAsync(ana, current.Id);

        (await RunAsync(linker, pictures)).State.Should().Be(SyncState.UpToDate);
        await AddAsync(linker, "notes", "Notes");
        (await linker.DisconnectAsync("main", Token)).Problem.Should().BeNull();

        // On Linux the empty lock file of a profile stays beside it.
        Directory.EnumerateFiles(Places.Profiles, "*.json").Should().BeEmpty();
    }

    [Fact]
    public async Task Add_WhenTheMainFolderWasRemoved_MayFollowEverythingAgain()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        var pictures = await AddAsync(linker, "pictures", "Pictures");
        Write("pictures/b.jpg", "two");
        await RunAsync(linker, pictures);
        await linker.RemoveAsync("main", Token);
        Write("again/a.txt", "one");

        (await linker.AddAsync("main", new FolderPair(PathOf("again"), string.Empty, []), Token)).Should().Be(("main", (LinkProblem?)null));
        await RunAsync(linker, "main");

        (await ana.NamesAsync(string.Empty)).Should().BeEquivalentTo("a.txt", "Pictures");
        Directory.Exists(PathOf("again/Pictures")).Should().BeFalse("another link has it");
    }

    [Fact]
    public async Task OpenOrChange_WhenTheFolderWasRemovedElsewhere_SaysItIsNotLinked()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        await AddAsync(linker, "pictures", "Pictures");
        await linker.RemoveAsync("main", Token);

        (await linker.OpenAsync("main", _ => { }, Token)).Problem.Should().BeEquivalentTo(new { Kind = LinkProblemKind.NotLinked });
        (await linker.ChangeAsync("main", new FolderPair(PathOf("main"), "Work", []), Token)).Should().BeEquivalentTo(new { Kind = LinkProblemKind.NotLinked });
        (await linker.ExcludeAsync("main", ["a"], [], Token)).Should().BeEquivalentTo(new { Kind = LinkProblemKind.NotLinked });
    }

    [Fact]
    public async Task Remove_WhenTheLastRoundOfTheMainOneLeftOutMore_KeepsThatChoice()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var added = await AddAsync(await ConnectAsync(factory, ana), "pictures", "Pictures");
        var linker = LinkerOf(factory, LeaveOutMoreAsync);

        (await linker.RemoveAsync(added, Token)).Problem.Should().BeNull();

        ((await linker.LoadAsync("main", Token))?.ExcludedFolders).Should().BeEquivalentTo("Pictures", "late");

        async Task LeaveOutMoreAsync(string name)
        {
            var profile = await SyncProfile.LoadAsync(Places.ProfileFile(name), Token) ?? throw new InvalidOperationException("The link is there.");
            await (profile with { ExcludedFolders = ["late"] }).SaveAsync(Places.ProfileFile(name), Token);
        }
    }

    [Fact]
    public async Task Connect_WhenADisconnectWasCutShort_StartsAgain()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        var pictures = await AddAsync(linker, "pictures", "Pictures");
        await linker.RemoveAsync("main", Token);
        File.Delete(Places.ProfileFile(pictures));
        var password = (await CreateAppPasswordAsync(ana, "Again")).Password;

        (await linker.ConnectAsync("main", "https://localhost", "ana", PathOf("main"), () => password, Token)).Problem.Should().BeNull();

        (await RunAsync(linker, "main")).State.Should().Be(SyncState.UpToDate);
    }

    [Theory]
    [InlineData("read")]
    [InlineData("write")]
    public async Task Add_WhenTheFolderIsSharedByAnother_FollowsTheRightGiven(string right)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var share = await ShareAsync(ana, bob, "Team", right);
        (await ana.UploadAsync("Team/plan.txt")).Dispose();
        var linker = await ConnectAsync(factory, bob, userName: "bob");
        var given = (await linker.ReadSharesAsync("main", Token)).Should().ContainSingle().Which;
        var (added, problem) = await linker.AddAsync("main", new FolderPair(PathOf("team"), string.Empty, []) { Share = given }, Token);
        problem.Should().BeNull();
        await RunAsync(linker, added ?? string.Empty);
        Write("team/mine.txt", "from bob");
        (await ana.MoveAsync("Team", "Club")).EnsureSuccessStatusCode();

        var status = await RunAsync(linker, added ?? string.Empty);
        await RunAsync(linker, "main");

        given.Id.Should().Be(share);
        File.Exists(PathOf("team/plan.txt")).Should().BeTrue();
        Directory.EnumerateFiles(PathOf("main")).Should().BeEmpty("a share is not among the own files");
        status.IsReadOnly.Should().Be(right is "read");
        (await ana.NamesAsync("Club")).Contains("mine.txt").Should().Be(right is "write");
        (await File.ReadAllTextAsync(PathOf("team/mine.txt"), Token)).Should().Be("from bob");
    }

    [Fact]
    public async Task Run_WhenTheShareIsTakenBack_StopsAndKeepsTheCopy()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var share = await ShareAsync(ana, bob, "Team", "write");
        (await ana.UploadAsync("Team/plan.txt")).Dispose();
        var linker = await ConnectAsync(factory, bob, userName: "bob");
        var (added, _) = await linker.AddAsync("main", new FolderPair(PathOf("team"), string.Empty, []) { Share = (await linker.ReadSharesAsync("main", Token))[0] }, Token);
        await RunAsync(linker, added ?? string.Empty);
        (await ana.Api.DeleteAsync($"/api/shares/{share}", Token)).EnsureSuccessStatusCode();

        var stopped = await RunAsync(linker, added ?? string.Empty);
        var password = (await CreateAppPasswordAsync(bob, "Another")).Password;
        var changed = await linker.ChangePasswordAsync("main", password, Token);

        stopped.State.Should().Be(SyncState.ShareGone);
        File.Exists(PathOf("team/plan.txt")).Should().BeTrue();
        (await RunAsync(linker, "main")).State.Should().Be(SyncState.UpToDate);
        changed.Should().BeNull("a share taken back must not keep the account from a new password");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangePassword_WhenOnlySharesAreLeftAndOneIsTakenBack_KeepsTheNewOne(bool isOneLeft)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var shares = new[] { await ShareAsync(ana, bob, "Team", "write"), await ShareAsync(ana, bob, "Club", "write") };
        var linker = await ConnectAsync(factory, bob, userName: "bob");
        foreach (var share in await linker.ReadSharesAsync("main", Token))
        {
            (await linker.AddAsync("main", new FolderPair(PathOf(share.Name), string.Empty, []) { Share = share }, Token)).Problem.Should().BeNull();
        }

        (await linker.RemoveAsync("main", Token)).Problem.Should().BeNull();
        var first = (await linker.LoadAddedAsync("main", Token))[0].Profile.Share;
        foreach (var share in shares.Where(share => !isOneLeft || share == first))
        {
            (await ana.Api.DeleteAsync($"/api/shares/{share}", Token)).EnsureSuccessStatusCode();
        }

        var password = (await CreateAppPasswordAsync(bob, "Another")).Password;

        (await linker.ChangePasswordAsync("main", password, Token)).Should().BeNull();
        (await FluentActions.Awaiting(() => linker.ChangePasswordAsync("main", "wrong", Token)).Should().ThrowAsync<ServerUnavailableException>()).Which.Problem.Should().Be(ServerProblem.SignInRefused);
    }

    [Fact]
    public async Task Add_WhenItIsOfAShare_IsHiddenFromAnOlderVersion()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ShareAsync(ana, bob, "Team", "write");
        var linker = await ConnectAsync(factory, bob, userName: "bob");

        var (added, _) = await linker.AddAsync("main", new FolderPair(PathOf("team"), string.Empty, []) { Share = (await linker.ReadSharesAsync("main", Token))[0] }, Token);

        // An older version reads every .json file there. Not knowing of shares, it would take this link for all the user's files.
        Directory.EnumerateFiles(Places.Profiles, "*.json").Select(Path.GetFileName).Should().Equal("main.json");
        (await SyncProfile.LoadAllAsync(Places, Token)).Select(link => link.Name).Should().BeEquivalentTo("main", added);
    }

    [Fact]
    public async Task Add_WhenTheFileIsSharedAlone_FollowsItAndNothingElse()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Team");
        (await ana.UploadAsync("Team/plan.txt")).Dispose();
        (await ana.UploadAsync("Team/private.txt")).Dispose();
        await ShareAsync(ana, bob, "Team/plan.txt", "write", isThere: true);
        var linker = await ConnectAsync(factory, bob, userName: "bob");
        var (added, problem) = await linker.AddAsync("main", new FolderPair(PathOf("team"), string.Empty, ["plan.txt"]) { Share = (await linker.ReadSharesAsync("main", Token))[0] }, Token);
        problem.Should().BeNull();
        await RunAsync(linker, added ?? string.Empty);
        Write("team/plan.txt", "changed by bob");
        Write("team/notes.txt", "stays here");

        await RunAsync(linker, added ?? string.Empty);

        Directory.EnumerateFiles(PathOf("team")).Select(Path.GetFileName).Should().BeEquivalentTo("plan.txt", "notes.txt");
        using var read = await ana.DownloadAsync("Team/plan.txt");
        (await read.Content.ReadAsStringAsync(Token)).Should().Be("changed by bob");
        (await ana.NamesAsync("Team")).Should().Equal("plan.txt", "private.txt");
    }

    private static async Task<Guid> ShareAsync(ShareTestSession owner, ShareTestSession guest, string path, string right, bool isThere = false)
    {
        if (!isThere)
        {
            await owner.CreateFolderAsync(path);
        }

        var share = await owner.ShareAsync(path);
        (await owner.GrantAsync(share, "user", guest.UserId, right)).EnsureSuccessStatusCode();
        return share;
    }

    private static async Task RevokeAllButAsync(ShareTestSession ana, Guid kept)
    {
        using var answer = await ana.Api.Client.GetAsync(new Uri("/api/account/app-passwords", UriKind.Relative), Token);
        foreach (var id in (await answer.ReadJsonAsync(Token)).EnumerateArray().Select(each => each.GetProperty("id").GetGuid()).Where(id => id != kept).ToList())
        {
            (await ana.Api.DeleteAsync($"/api/account/app-passwords/{id}", Token)).Dispose();
        }
    }

    private string PathOf(string path) => Path.Combine([_place.FullName, .. path.Split('/')]);

    private void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(path)) ?? _place.FullName);
        File.WriteAllText(PathOf(path), content);
    }

    // The keyring refuses, or the user gives up: the state must still be about the folder the profile names.
    [Fact]
    public async Task Change_WhenItIsGivenUpAtTheEnd_LeavesTheLinkAsItWas()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var linker = await ConnectAsync(factory, ana);
        Write("main/a.txt", "one");
        await RunAsync(linker, "main");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var stopped = new ProfileLinker(Places, new SyncSettings { SettleTime = TimeSpan.Zero }, _ => new StoppingHandler(factory.Server.CreateHandler(), stop), NullLoggerFactory.Instance, release: null);
        var change = () => stopped.ChangeAsync("main", new FolderPair(PathOf("elsewhere"), "New", []), stop.Token);

        await change.Should().ThrowAsync<OperationCanceledException>();
        var status = await RunAsync(linker, "main");

        status.State.Should().Be(SyncState.UpToDate);
    }

    /// <summary>Gives up once the folder is made in Tidhold, which is the last request of a change.</summary>
    private sealed class StoppingHandler(HttpMessageHandler inner, CancellationTokenSource stop) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken);
            if (string.Equals(request.Method.Method, "MKCOL", StringComparison.Ordinal))
            {
                response.Content = new StoppingContent(stop);
            }

            return response;
        }
    }

    /// <summary>Gives up as soon as the answer was read and let go, whatever the speed of the computer.</summary>
    private sealed class StoppingContent(CancellationTokenSource stop) : ByteArrayContent([])
    {
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                stop.Cancel();
            }
        }
    }

    private async Task<ProfileLinker> ConnectAsync(TidholdServerFactory factory, ShareTestSession ana, string remoteFolder = "", string userName = "ana")
    {
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var linker = LinkerOf(factory);
        (await linker.ConnectAsync("main", "https://localhost", userName, PathOf("main"), () => password, Token, remoteFolder)).Problem.Should().BeNull();
        return linker;
    }

    private ProfileLinker LinkerOf(TidholdServerFactory factory, Func<string, Task>? release = null) =>
        new(Places, new SyncSettings { SettleTime = TimeSpan.Zero }, _ => factory.Server.CreateHandler(), NullLoggerFactory.Instance, release);

    private async Task<string> AddAsync(ProfileLinker linker, string folder, string remote, params string[] files)
    {
        var (name, problem) = await linker.AddAsync("main", new FolderPair(PathOf(folder), remote, files), Token);
        problem.Should().BeNull();
        return name ?? throw new InvalidOperationException("The folder was not added.");
    }

    private async Task<LinkProblemKind?> ProblemAsync(ProfileLinker linker, string folder, string remote) =>
        (await linker.AddAsync("main", new FolderPair(PathOf(folder), remote, []), Token)).Problem?.Kind;

    private static async Task<SyncStatus> RunAsync(ProfileLinker linker, string name)
    {
        SyncStatus? last = null;
        var (session, problem) = await linker.OpenAsync(name, status => last = status, Token);
        problem.Should().BeNull();
        using var open = session ?? throw new InvalidOperationException("The link did not open.");
        await open.Runner.RunOnceAsync(Token);
        return last ?? throw new InvalidOperationException("The round told nothing.");
    }
}
