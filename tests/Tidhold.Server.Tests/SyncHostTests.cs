extern alias desktop;

using System.Collections.Concurrent;
using AwesomeAssertions;
using desktop::Tidhold.Sync.Desktop.Link;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Tidhold.Server.Data;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Rounds;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>The service behind the window of Tidhold Sync, against the real server (ADR 0059).</summary>
public sealed class SyncHostTests : IDisposable
{
    private readonly DirectoryInfo _place = Directory.CreateTempSubdirectory("tidhold-sync-host-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Folder => Path.Combine(_place.FullName, "files");

    private SyncPlaces Places => new(Path.Combine(_place.FullName, "config"), Path.Combine(_place.FullName, "data"));

    public void Dispose() => _place.Delete(recursive: true);

    [Fact]
    public async Task Host_WhenLinkedPausedAndStartedAgain_SynchronisesOnlyWhileItRuns()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("first.txt")).Dispose();
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await using (var host = Host(factory))
        {
            (await host.ConnectAsync("https://localhost", "ana", Folder, password, Token)).Should().BeNull();
            await UntilAsync(() => File.Exists(FileOf("first.txt")) && MainOf(host)?.Status?.State == SyncState.UpToDate);
            ChangesOf(host).Should().ContainSingle(change => change.Path.Equals("first.txt", StringComparison.Ordinal));

            await host.PauseAsync();
            (await ana.UploadAsync("second.txt")).Dispose();
            (MainOf(host)?.Status).Should().BeNull();
            File.Exists(FileOf("second.txt")).Should().BeFalse();

            await host.ResumeAsync();
            await UntilAsync(() => File.Exists(FileOf("second.txt")));
        }

        await using var next = Host(factory);
        await next.StartAsync(Token);
        await UntilAsync(() => MainOf(next)?.Status?.State == SyncState.UpToDate);
        next.Profile.Should().NotBeNull();
        ChangesOf(next).Should().HaveCount(2, "the last changes are remembered");
    }

    [Fact]
    public async Task Host_WhenManyFilesGo_DoesNotCallTheWindowForEachOfThem()
    {
        const int files = 60;
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        Directory.CreateDirectory(Folder);
        for (var file = 0; file < files; file++)
        {
            await File.WriteAllTextAsync(FileOf($"{file}.txt"), "content", Token);
            File.SetLastWriteTimeUtc(FileOf($"{file}.txt"), DateTime.UtcNow.AddMinutes(-1));
        }

        var calls = 0;
        await using var host = Host(factory);
        host.Updated += (_, _) => Interlocked.Increment(ref calls);

        (await host.ConnectAsync("https://localhost", "ana", Folder, password, Token)).Should().BeNull();
        await UntilAsync(() => MainOf(host)?.Status?.State == SyncState.UpToDate);

        ChangesOf(host).Should().HaveCount(host.Settings.RecentChanges);
        calls.Should().BeLessThan(files / 2, "thousands of small files would leave the window no time to answer");
    }

    [Fact]
    public async Task Host_WhenDeletionsAreAgreedTo_TellsThatTheAnswerIsAtWorkUntilTheyAreDone()
    {
        string[] names = ["a.txt", "b.txt", "c.txt"];
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        foreach (var name in names)
        {
            (await ana.UploadAsync(name)).Dispose();
        }

        Directory.CreateDirectory(Places.Profiles);
        await File.WriteAllTextAsync(Places.SettingsFile, """{ "TidholdSync": { "MaximumDeletions": 1, "SettleTime": "00:00:00" } }""", Token);
        var held = new HeldDeletions(factory.Server.CreateHandler());
        await using var host = new SyncHost(Places, (_, _) => held, action => action(), NullLoggerFactory.Instance);
        (await host.ConnectAsync("https://localhost", "ana", Folder, password, Token)).Should().BeNull();
        await UntilAsync(() => names.All(name => File.Exists(FileOf(name))) && MainOf(host)?.Status?.State == SyncState.UpToDate);
        Array.ForEach(names, name => File.Delete(FileOf(name)));
        await UntilAsync(() => MainOf(host)?.Settled?.Deletions == names.Length);

        host.Answer(SyncProfile.DefaultName, new DeletionAnswer(DeletionChoice.DeleteToo, names.Length, MainOf(host)?.Settled?.Pending));
        var atOnce = MainOf(host)?.Answering;
        await held.IsAsked.WaitAsync(TimeSpan.FromSeconds(20), Token);
        var (during, counted) = (MainOf(host)?.Answering, MainOf(host)?.ReadDeletions());
        held.Release();
        await UntilAsync(() => MainOf(host)?.Settled?.State == SyncState.UpToDate);

        atOnce.Should().NotBeNull();
        during.Should().BeSameAs(atOnce);
        counted.Should().Be(new DeletionProgress(0, names.Length));
        (MainOf(host)?.Answering).Should().BeNull();
        (await ana.NamesAsync(string.Empty)).Should().BeEmpty();
    }

    [Fact]
    public async Task Host_WhenTheServerIsLostAfterAnAnswer_StillShowsTheDeletionsAtWork()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        (await ana.UploadAsync("a.txt")).Dispose();
        (await ana.UploadAsync("b.txt")).Dispose();
        Directory.CreateDirectory(Places.Profiles);
        await File.WriteAllTextAsync(Places.SettingsFile, """{ "TidholdSync": { "MaximumDeletions": 1, "SettleTime": "00:00:00", "RetryDelay": "00:00:05" } }""", Token);
        var lost = new LostServer(factory.Server.CreateHandler());
        await using var host = new SyncHost(Places, (_, _) => lost, action => action(), NullLoggerFactory.Instance);
        (await host.ConnectAsync("https://localhost", "ana", Folder, password, Token)).Should().BeNull();
        await UntilAsync(() => File.Exists(FileOf("a.txt")) && File.Exists(FileOf("b.txt")) && MainOf(host)?.Status?.State == SyncState.UpToDate);
        File.Delete(FileOf("a.txt"));
        File.Delete(FileOf("b.txt"));
        await UntilAsync(() => MainOf(host)?.Settled?.Deletions == 2);

        lost.IsLost = true;
        host.Answer(SyncProfile.DefaultName, new DeletionAnswer(DeletionChoice.DeleteToo, 2, MainOf(host)?.Settled?.Pending));
        await UntilAsync(() => MainOf(host)?.Status?.State == SyncState.Offline);
        var (answering, settled) = (MainOf(host)?.Answering, MainOf(host)?.Settled);
        lost.IsLost = false;
        await UntilAsync(() => MainOf(host)?.Settled?.State == SyncState.UpToDate);

        answering.Should().NotBeNull();
        (settled?.Deletions).Should().Be(2, "the page shows the answer beside them");
        (await ana.NamesAsync(string.Empty)).Should().BeEmpty();
    }

    // Restarting the server emptied the page, as if all had been put right.
    [Fact]
    public async Task Host_WhenTheServerIsLost_KeepsWhatTheUserHasToCheck()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        Directory.CreateDirectory(Folder);
        await File.WriteAllTextAsync(FileOf("star\u0086.txt"), "a name with an invisible character", Token);
        await File.WriteAllTextAsync(FileOf("a (conflict PC 2026-12-26 11-05-12).txt"), "another version", Token);
        await File.WriteAllTextAsync(FileOf("a.txt"), "one", Token);
        var lost = new LostServer(factory.Server.CreateHandler());
        await using var host = new SyncHost(Places, (_, _) => lost, action => action(), NullLoggerFactory.Instance);
        (await host.ConnectAsync("https://localhost", "ana", Folder, password, Token)).Should().BeNull();
        await UntilAsync(() => MainOf(host)?.Settled is { State: SyncState.HasProblems, Conflicts.Count: 1 });

        lost.IsLost = true;
        host.Synchronise();
        await UntilAsync(() => MainOf(host)?.Status?.State == SyncState.Offline);
        var before = MainOf(host)?.Settled;
        var isEnded = await host.EndConflictAsync(SyncProfile.DefaultName, "a (conflict PC 2026-12-26 11-05-12).txt", keepCopy: false);

        (before?.Problems ?? []).Should().ContainSingle().Which.Path.Should().Be("star\u0086.txt");
        (before?.Conflicts ?? []).Should().ContainSingle();
        isEnded.Should().BeTrue();
        (MainOf(host)?.Settled?.Conflicts ?? []).Should().BeEmpty("the user ended it");
    }

    [Theory]
    [InlineData(ConflictChoice.Original, "one", 1)]
    [InlineData(ConflictChoice.Copy, "newest", 1)]
    [InlineData(ConflictChoice.Both, "one", 3)]
    public async Task Host_WhenConflictsAreEndedAtOnce_KeepsTheVersionChosenAndTellsOfThemNoMore(ConflictChoice choice, string expected, int files)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        string[] copies = ["a (conflict PC 2026-12-26 11-05-12).txt", "a (conflict PC 2026-12-27 11-05-12).txt"];
        Directory.CreateDirectory(Folder);
        await File.WriteAllTextAsync(FileOf("a.txt"), "one", Token);
        await File.WriteAllTextAsync(FileOf(copies[0]), "older", Token);
        await File.WriteAllTextAsync(FileOf(copies[1]), "newest", Token);
        await using var host = Host(factory);
        await host.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        await UntilAsync(() => MainOf(host)?.Settled is { State: SyncState.UpToDate, Conflicts.Count: 2 });

        var left = await host.EndConflictsAsync(SyncProfile.DefaultName, [copies[1], copies[0], "gone (conflict PC 2026-12-26 11-05-12).txt"], choice);
        host.Synchronise();
        await UntilAsync(() => MainOf(host)?.Settled is { State: SyncState.UpToDate });

        string.Join(", ", left).Should().Be(choice == ConflictChoice.Both ? string.Empty : "gone (conflict PC 2026-12-26 11-05-12).txt");
        (await File.ReadAllTextAsync(FileOf("a.txt"), Token)).Should().Be(expected);
        Directory.EnumerateFiles(Folder).Should().HaveCount(files);
        var told = (MainOf(host)?.Settled?.Conflicts ?? []).Where(path => MainOf(host)?.Profile.Ignored.Contains(IgnoredProblem.OfConflict(path)) != true);
        told.Should().BeEmpty();
    }

    [Fact]
    public async Task Host_WhenTwoComputersSetCopiesAside_KeepsTheLatestAndLeavesAFileWrittenSince()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        string[] copies = ["a (conflict Zeta 2026-01-01 11-05-12).txt", "a (conflict Alpha 2026-12-27 11-05-12).txt", "b (conflict PC 2026-12-27 11-05-12).txt"];
        Directory.CreateDirectory(Folder);
        foreach (var (name, content) in new[] { ("a.txt", "one"), (copies[0], "older"), (copies[1], "newest"), ("b.txt", "one"), (copies[2], "two") })
        {
            await File.WriteAllTextAsync(FileOf(name), content, Token);
        }

        await using var host = Host(factory);
        await host.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        await UntilAsync(() => MainOf(host)?.Settled is { State: SyncState.UpToDate, Conflicts.Count: 3 });
        await File.WriteAllTextAsync(FileOf("b.txt"), "written while the list was on the screen", Token);

        // At once: the next round tells of the change, some seconds later.
        var left = await host.EndConflictsAsync(SyncProfile.DefaultName, copies, ConflictChoice.Copy);

        left.Should().Equal(copies[2]);
        (await File.ReadAllTextAsync(FileOf("a.txt"), Token)).Should().Be("newest");
        (await File.ReadAllTextAsync(FileOf("b.txt"), Token)).Should().StartWith("written");
    }

    // The latest copy was written since the list was made. An older one must not take the place meanwhile.
    [Fact]
    public async Task Host_WhenTheLatestCopyWasWrittenSince_LeavesTheFileAndAllItsCopies()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        string[] copies = ["a (conflict PC 2026-12-26 11-05-12).txt", "a (conflict PC 2026-12-27 11-05-12).txt", "b (conflict PC 2026-12-27 11-05-12).txt"];
        Directory.CreateDirectory(Folder);
        foreach (var name in copies.Concat(["a.txt", "b.txt"]))
        {
            await File.WriteAllTextAsync(FileOf(name), "the version of " + name, Token);
        }

        await using var host = Host(factory);
        await host.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        await UntilAsync(() => MainOf(host)?.Settled is { State: SyncState.UpToDate, Conflicts.Count: 3 });
        await File.WriteAllTextAsync(FileOf(copies[1]), "still being written", Token);

        // Received from another computer, a file keeps the date it had there.
        await File.WriteAllTextAsync(FileOf("b.txt"), "just received", Token);
        File.SetLastWriteTimeUtc(FileOf("b.txt"), DateTime.UtcNow.AddYears(-1));

        var left = await host.EndConflictsAsync(SyncProfile.DefaultName, copies, ConflictChoice.Copy);

        left.Should().BeEquivalentTo(copies);
        (await File.ReadAllTextAsync(FileOf("a.txt"), Token)).Should().Be("the version of a.txt");
        (await File.ReadAllTextAsync(FileOf("b.txt"), Token)).Should().Be("just received");
    }

    // What the copy left out did not leave because the user deleted it: it comes back.
    [Fact]
    public async Task Host_WhenAnotherComputerNamedTheFolder_TakesItBackAndDeletesNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        Directory.CreateDirectory(Folder);
        await File.WriteAllTextAsync(FileOf("a.txt"), "one", Token);
        await File.WriteAllTextAsync(FileOf("b.txt"), "two", Token);
        await using var host = Host(factory);
        await host.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        await UntilAsync(async () => (await ana.NamesAsync(string.Empty)).Count() == 2 && MainOf(host)?.Status is { State: SyncState.UpToDate });
        await File.WriteAllTextAsync(Path.Combine(Folder, SyncFolder.OwnFolderName, "folder-id"), "0123456789abcdef0123456789abcdef", Token);
        File.Delete(FileOf("b.txt"));
        host.Synchronise();
        await UntilAsync(() => MainOf(host)?.Status is { State: SyncState.FolderOfAnother });

        await host.TakeFolderBackAsync(SyncProfile.DefaultName);
        await UntilAsync(() => MainOf(host)?.Status is { State: SyncState.UpToDate } && File.Exists(FileOf("b.txt")));

        (await ana.NamesAsync(string.Empty)).Should().BeEquivalentTo("a.txt", "b.txt");
    }

    // The next round compares everything, which may take an hour: the page must not empty meanwhile.
    [Fact]
    public async Task Host_WhenAFileLeftAloneIsExcluded_ShowsTheOthersAtOnce()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        Directory.CreateDirectory(Folder);
        await File.WriteAllTextAsync(FileOf("star\u0086.txt"), "a name with an invisible character", Token);
        await File.WriteAllTextAsync(FileOf("moon\u0086.txt"), "another", Token);
        await using var host = Host(factory);
        await host.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        await UntilAsync(() => MainOf(host)?.Settled is { Problems.Count: 2 });
        await host.IgnoreAsync(SyncProfile.DefaultName, [new IgnoredProblem("moon\u0086.txt", nameof(SyncProblemKind.Name))]);

        var answer = await host.ExcludeAsync(SyncProfile.DefaultName, [], [], new FilterChange([ExclusionFilter.At("star\u0086.txt", isFolder: false)], []));

        answer.Problem.Should().BeNull();
        (MainOf(host)?.Settled?.Problems ?? []).Should().ContainSingle().Which.Path.Should().Be("moon\u0086.txt");
        await UntilAsync(() => MainOf(host)?.Status is { State: SyncState.HasProblems, Problems.Count: 1 });
        (MainOf(host)?.Profile.Ignored ?? []).Should().ContainSingle("the choice stays with the link");
        await host.StopIgnoringAsync();
        (MainOf(host)?.Profile.Ignored ?? []).Should().BeEmpty();
    }

    // Tens of thousands of files take an hour. The user must be able to pause, or to leave out more, meanwhile.
    [Fact]
    public async Task Host_WhileFilesGoToTheTrash_StillPausesAndExcludesButTakesNothingBack()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        Directory.CreateDirectory(FileOf("build"));
        await File.WriteAllTextAsync(FileOf("build/a.txt"), "one", Token);
        var arrived = new TaskCompletionSource();
        var goOn = new TaskCompletionSource();
        await using var host = new SyncHost(Places, (_, _) => new SlowDeletions(factory.Server.CreateHandler(), arrived, goOn.Task), action => action(), NullLoggerFactory.Instance);
        await host.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        await UntilAsync(() => MainOf(host)?.Status?.State == SyncState.UpToDate);
        var build = ExclusionFilter.At("build", isFolder: true);
        var (_, found) = await host.ExcludeAsync(SyncProfile.DefaultName, [], [], new FilterChange([build], []));
        var trashing = host.TrashLeftOutAsync(SyncProfile.DefaultName, found, _ => { }, Token);
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);

        await host.PauseAsync().WaitAsync(TimeSpan.FromSeconds(10), Token);
        await host.ExcludeAsync(SyncProfile.DefaultName, [], [], new FilterChange([ExclusionFilter.At("other", isFolder: true)], [])).WaitAsync(TimeSpan.FromSeconds(10), Token);
        var takingBack = host.ExcludeAsync(SyncProfile.DefaultName, [], [], new FilterChange([], [build]));
        await Task.Delay(TimeSpan.FromMilliseconds(300), Token);
        var isEarly = takingBack.IsCompleted;
        var isExplained = host.IsWaitingForTrash;
        goOn.SetResult();

        (await trashing).Should().Be(0);
        (await takingBack).Problem.Should().BeNull();
        (isExplained, host.IsWaitingForTrash).Should().Be((true, false));
        isEarly.Should().BeFalse("synchronised again meanwhile, the deletion would reach this computer");
        File.Exists(FileOf("build/a.txt")).Should().BeTrue();
        (MainOf(host)?.Profile.Filters ?? []).Should().ContainSingle().Which.Pattern.Should().Contain("other");
    }

    // Otherwise the same file, left alone again a year later, would go unsaved without a word.
    [Fact]
    public async Task Host_WhenAnIgnoredFileIsPutRight_IgnoresItNoMore()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        Directory.CreateDirectory(Folder);
        await File.WriteAllTextAsync(FileOf("star\u0086.txt"), "a name with an invisible character", Token);
        await using var host = Host(factory);
        await host.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        await UntilAsync(() => MainOf(host)?.Settled is { Problems.Count: 1 });
        await host.IgnoreAsync(SyncProfile.DefaultName, [new IgnoredProblem("star\u0086.txt", nameof(SyncProblemKind.Name))]);
        (MainOf(host)?.Profile.Ignored ?? []).Should().ContainSingle();

        File.Move(FileOf("star\u0086.txt"), FileOf("star.txt"));

        // Without a window thread, this test can read the state a moment before the list that goes with it.
        await UntilAsync(() => MainOf(host) is { Status.State: SyncState.UpToDate, Profile.Ignored.Count: 0 });
        await UntilAsync(() => SyncProfile.LoadAsync(Places.ProfileFile(SyncProfile.DefaultName), Token).GetAwaiter().GetResult() is { Ignored.Count: 0 });
    }

    [Fact]
    public async Task Host_WhenPausedAfterAnAnswer_AsksAgain()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await using var host = Host(factory);
        await host.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        await UntilAsync(() => MainOf(host)?.Status?.State == SyncState.UpToDate);
        host.Answer(SyncProfile.DefaultName, new DeletionAnswer(DeletionChoice.DeleteToo, 3));
        var given = MainOf(host)?.Answering;

        await host.PauseAsync();

        given.Should().NotBeNull();
        (MainOf(host)?.Answering).Should().BeNull();
    }

    [Fact]
    public async Task Host_WhenTheStateMovesAndAFolderIsLeftOut_GoesOnWithoutLosingAnything()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        Directory.CreateDirectory(Path.Combine(Folder, "photos"));
        await File.WriteAllTextAsync(FileOf("photos/a.txt"), "one", Token);
        await using var host = Host(factory);
        await host.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        await UntilAsync(() => ChangesOf(host).Any(change => string.Equals(change.Path, "photos/a.txt", StringComparison.Ordinal)));

        var elsewhere = Path.Combine(_place.FullName, "elsewhere");
        (await host.MoveStateAsync(elsewhere, Token)).Should().BeNull();
        await host.ExcludeAsync(SyncProfile.DefaultName, ["photos"], []);
        File.Delete(FileOf("photos/a.txt"));
        await File.WriteAllTextAsync(FileOf("b.txt"), "two", Token);
        await UntilAsync(() => ChangesOf(host).Any(change => string.Equals(change.Path, "b.txt", StringComparison.Ordinal)));

        host.StateFolder.Should().Be(elsewhere);
        Directory.Exists(Path.Combine(elsewhere, SyncProfile.DefaultName)).Should().BeTrue();
        (await ana.NamesAsync("photos")).Should().Equal("a.txt");
        (host.Profile?.ExcludedFolders ?? []).Should().Equal("photos");
    }

    [Fact]
    public async Task Host_WhenTheFirstFolderIsRemoved_GoesOnWithTheOthers()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var pictures = Path.Combine(_place.FullName, "pictures");
        Directory.CreateDirectory(pictures);
        await using var host = Host(factory);
        await host.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        await host.AddAsync(new FolderPair(pictures, "Pictures", []), Token);

        (await host.RemoveAsync(SyncProfile.DefaultName)).Should().BeNull();

        host.Links.Should().ContainSingle().Which.Profile.Folder.Should().Be(pictures);
        host.Profile.Should().NotBeNull("the computer is still linked to the account");
        await File.WriteAllTextAsync(Path.Combine(pictures, "a.jpg"), "one", Token);
        await UntilAsync(() => host.Links[0].Changes.Any(change => string.Equals(change.Path, "a.jpg", StringComparison.Ordinal)));
        (await host.BrowseAsync(string.Empty, share: null, Token)).Select(entry => entry.Name).Should().Contain("Pictures");
    }

    [Fact]
    public async Task Host_WhenLinksChangeWhileOthersRun_FollowsThem()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var pictures = Path.Combine(_place.FullName, "pictures");
        Directory.CreateDirectory(Path.Combine(pictures, "raw"));
        await File.WriteAllTextAsync(Path.Combine(pictures, "raw", "a.jpg"), "one", Token);
        await using var host = Host(factory);
        await host.ConnectAsync("https://localhost", "ana", Folder, password, Token);

        (await host.AddAsync(new FolderPair(pictures, "Pictures", []), Token)).Should().BeNull();
        await UntilAsync(() => host.Links.Count == 2 && host.Links.All(link => link.Status?.State == SyncState.UpToDate));
        var added = host.Links[1].Name;
        await UntilAsync(async () => (await host.ListAsync(added, "raw")).Any(entry => string.Equals(entry.Path, "raw/a.jpg", StringComparison.Ordinal)));
        await host.PauseAsync(added);
        host.Links.Select(link => link.IsPaused).Should().Equal(false, true);
        await host.ResumeAsync(added);
        await host.ExcludeAsync(added, ["raw/a.jpg"], []);
        File.Delete(Path.Combine(pictures, "raw", "a.jpg"));
        await File.WriteAllTextAsync(Path.Combine(pictures, "b.jpg"), "two", Token);
        await UntilAsync(() => host.Links[1].Changes.Any(change => string.Equals(change.Path, "b.jpg", StringComparison.Ordinal)));
        (await ana.NamesAsync("Pictures/raw")).Should().Equal(["a.jpg"], "a file left out is not deleted");

        (await host.RemoveAsync(added)).Should().BeNull();

        host.Links.Should().ContainSingle();
        File.Exists(Path.Combine(pictures, "b.jpg")).Should().BeTrue();
    }

    [Fact]
    public async Task Host_WhenAFolderHasNothingToDoWithTheOthers_DoesNotStopThem()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await using var host = await HostWithTwoFoldersAsync(factory, ana, "Documents");
        var stopped = StoppedLinksOf(host);
        var other = Directory.CreateDirectory(Path.Combine(_place.FullName, "music", "live")).Parent?.FullName ?? string.Empty;

        (await host.AddAsync(new FolderPair(other, "Music", []), Token)).Should().BeNull();
        var added = host.Links.Single(link => string.Equals(link.Profile.Folder, other, StringComparison.Ordinal)).Name;
        (await host.ChangeAsync(added, new FolderPair(other, "Songs", []) { Excluded = ["live"] }, Token)).Should().BeNull();
        (await host.RemoveAsync(added)).Should().BeNull();

        stopped.Keys.Should().NotContain(name => !string.Equals(name, added, StringComparison.Ordinal), "their comparison would start again from the beginning");
    }

    [Fact]
    public async Task Host_WhenAFolderIsRefused_StopsNoOther()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await using var host = await HostWithTwoFoldersAsync(factory, ana, string.Empty);
        var stopped = StoppedLinksOf(host);

        ((await host.AddAsync(new FolderPair(Path.Combine(_place.FullName, "music"), "Pictures", []), Token))?.Kind).Should().Be(LinkProblemKind.RemoteFolderShared);

        stopped.Keys.Should().BeEmpty();
    }

    [Fact]
    public async Task Host_WhenAChangeFailsAfterItStoppedAnother_StartsThatOneAgain()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("Music")).Dispose();
        await using var host = await HostWithTwoFoldersAsync(factory, ana, string.Empty);
        var stopped = StoppedLinksOf(host);
        var music = Directory.CreateDirectory(Path.Combine(_place.FullName, "music")).FullName;

        ((await host.AddAsync(new FolderPair(music, "Music", []), Token))?.Kind).Should().Be(LinkProblemKind.RemoteFolderIsFile);

        stopped.Keys.Should().Equal(SyncProfile.DefaultName);
        await UntilAsync(() => host.Links.Count == 2 && host.Links.All(link => link.Settled is not null));
    }

    [Fact]
    public async Task Host_WhenTheWindowHasItsOwnThread_StopsTheOtherFolderThere()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var pictures = Directory.CreateDirectory(Path.Combine(_place.FullName, "pictures")).FullName;
        using var window = new WindowThread();

        await window.RunAsync(async () =>
        {
            await using var host = new SyncHost(Places, (_, _) => factory.Server.CreateHandler(), window.Post, NullLoggerFactory.Instance);
            (await host.ConnectAsync("https://localhost", "ana", Folder, password, Token)).Should().BeNull();
            (await host.AddAsync(new FolderPair(pictures, "Pictures", []), Token)).Should().BeNull();
            (await host.RemoveAsync(host.Links[1].Name)).Should().BeNull();
            host.Links.Should().ContainSingle();
        }).WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    [Fact]
    public async Task Host_WhenTheFolderIsTakenFromTheMainOne_StopsOnlyThatOne()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await using var host = await HostWithTwoFoldersAsync(factory, ana, string.Empty);
        Directory.CreateDirectory(FileOf("music"));
        await File.WriteAllTextAsync(FileOf("music/a.mp3"), "one", Token);
        await UntilAsync(() => ChangesOf(host).Any(change => string.Equals(change.Path, "music/a.mp3", StringComparison.Ordinal)));
        var stopped = StoppedLinksOf(host);

        (await host.AddAsync(new FolderPair(FileOf("music"), "Songs", []), Token)).Should().BeNull();

        stopped.Keys.Should().Equal(SyncProfile.DefaultName);
        await UntilAsync(async () => (await ana.NamesAsync("Songs")).Contains("a.mp3", StringComparer.Ordinal));
        await UntilAsync(() => host.Links.All(link => link.Status?.State == SyncState.UpToDate));
        (await ana.NamesAsync("music")).Should().Equal(["a.mp3"], "what the main folder no longer follows is not deleted");
    }

    [Fact]
    public async Task Host_WhenDisconnected_ForgetsTheLinkAndKeepsTheFiles()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("first.txt")).Dispose();
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await using var host = Host(factory);
        await host.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        await UntilAsync(() => MainOf(host)?.Status?.State == SyncState.UpToDate);

        (await host.DisconnectAsync()).Should().BeNull();

        host.Profile.Should().BeNull();
        File.Exists(FileOf("first.txt")).Should().BeTrue();
        File.Exists(Places.ProfileFile(SyncProfile.DefaultName)).Should().BeFalse();
    }

    [Fact]
    public async Task Host_WhenItEndsDuringAChange_StillClosesTheState()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var mute = new MuteHandler(factory.Server.CreateHandler());
        await using (var host = new SyncHost(Places, (_, _) => mute, action => action(), NullLoggerFactory.Instance))
        {
            await host.ConnectAsync("https://localhost", "ana", Folder, password, Token);
            await UntilAsync(() => MainOf(host)?.Status?.State == SyncState.UpToDate);
            mute.IsMute = true;
            var change = host.ChangePasswordAsync("another", CancellationToken.None);

            await host.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10), Token);

            await change.Awaiting(task => task).Should().ThrowAsync<OperationCanceledException>();
        }

        using var database = new Tidhold.Sync.State.SyncDatabase(Path.Combine(Places.StateFolder(SyncProfile.DefaultName), "sync.db"));
        database.WasCutShort.Should().BeFalse("the application ended by itself");
    }

    [Fact]
    public async Task Host_WhenTheProfileIsDamaged_SaysSoInsteadOfFailing()
    {
        using var factory = new TidholdServerFactory();
        Directory.CreateDirectory(Places.Profiles);
        await File.WriteAllTextAsync(Places.ProfileFile(SyncProfile.DefaultName), "{ damaged", Token);
        await using var host = Host(factory);

        await host.StartAsync(Token);

        host.Failure.Should().NotBeNullOrEmpty();
    }

    // Started with the session, the window is hidden: nobody would see that nothing is synchronised.
    [Fact]
    public async Task Host_WhenTheStateIsHeldForAMoment_OpensItAgainByItself()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await using (var before = Host(factory))
        {
            await before.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        }

        await File.WriteAllTextAsync(Places.SettingsFile, """{ "TidholdSync": { "RetryDelay": "00:00:05" } }""", Token);
        var database = Path.Combine(Places.StateFolder(SyncProfile.DefaultName), StateFiles.Database);
        File.Move(database, database + ".kept");
        Directory.CreateDirectory(database);
        await using var host = Host(factory);
        await host.StartAsync(Token);
        var failure = MainOf(host)?.Failure;

        Directory.Delete(database);
        File.Move(database + ".kept", database);

        await UntilAsync(() => MainOf(host)?.Status?.State == SyncState.UpToDate);
        failure.Should().NotBeNullOrEmpty();
        (MainOf(host)?.Failure).Should().BeNull();
    }

    [Fact]
    public async Task Host_WhenAnotherProgramHoldsTheLinkForAMoment_OpensItOnceItIsFree()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var before = Host(factory);
        await before.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        await File.WriteAllTextAsync(Places.SettingsFile, """{ "TidholdSync": { "RetryDelay": "00:00:05" } }""", Token);
        await using var host = Host(factory);
        await host.StartAsync(Token);
        var problem = MainOf(host)?.Problem;

        await before.DisposeAsync();

        await UntilAsync(() => MainOf(host)?.Status?.State == SyncState.UpToDate);
        (problem?.Kind).Should().Be(LinkProblemKind.InUse);
    }

    [Fact]
    public async Task Host_WhenAnAddedProfileIsDamaged_DoesNotSeemLinked()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await using (var before = Host(factory))
        {
            await before.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        }

        await File.WriteAllTextAsync(Places.ProfileFile("added"), "{ damaged", Token);
        await using var host = Host(factory);

        await host.StartAsync(Token);

        host.Failure.Should().NotBeNullOrEmpty();
        host.Profile.Should().BeNull("the window shows the failure on the page of a computer without a link");
    }

    /// <summary>A server that takes its time to delete.</summary>
    private sealed class HeldDeletions(HttpMessageHandler inner) : HttpMessageHandler
    {
        private readonly HttpMessageInvoker _inner = new(inner);
        private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task IsAsked => _asked.Task;

        public void Release() => _released.TrySetResult();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Delete)
            {
                _asked.TrySetResult();
                await _released.Task.WaitAsync(cancellationToken);
            }

            return await _inner.SendAsync(request, cancellationToken);
        }
    }

    /// <summary>A server whose connection is cut.</summary>
    private sealed class LostServer(HttpMessageHandler inner) : HttpMessageHandler
    {
        private readonly HttpMessageInvoker _inner = new(inner);

        public bool IsLost { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            IsLost ? throw new HttpRequestException("The connection is cut.") : _inner.SendAsync(request, cancellationToken);
    }

    /// <summary>A server that stops answering. It is given to several clients in turn, which each dispose it.</summary>
    private sealed class MuteHandler(HttpMessageHandler inner) : HttpMessageHandler
    {
        private readonly HttpMessageInvoker _inner = new(inner);

        public bool IsMute { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (IsMute)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            return await _inner.SendAsync(request, cancellationToken);
        }
    }

    private async Task<SyncHost> HostWithTwoFoldersAsync(TidholdServerFactory factory, ShareTestSession ana, string mainFolder)
    {
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var pictures = Directory.CreateDirectory(Path.Combine(_place.FullName, "pictures")).FullName;
        var host = Host(factory);
        (await host.ConnectAsync("https://localhost", "ana", Folder, password, Token, mainFolder)).Should().BeNull();
        (await host.AddAsync(new FolderPair(pictures, "Pictures", []), Token)).Should().BeNull();
        await UntilAsync(() => host.Links.All(link => link.Settled is not null));
        return host;
    }

    // What a link knew is forgotten when it stops, and told again only at the end of its next round.
    private static ConcurrentDictionary<string, bool> StoppedLinksOf(SyncHost host)
    {
        // Without a window, two tasks may tell a change at the same time.
        var stopped = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
        var known = host.Links.Select(link => link.Name).ToHashSet(StringComparer.Ordinal);
        host.Updated += (_, _) => host.Links.Where(link => known.Contains(link.Name) && link.Settled is null).ToList().ForEach(link => stopped[link.Name] = true);
        return stopped;
    }

    /// <summary>A thread that runs what is posted to it one by one, as the one of a window does.</summary>
    private sealed class WindowThread : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<Action> _posted = [];
        private readonly Thread _thread;

        public WindowThread()
        {
            _thread = new Thread(Run) { IsBackground = true };
            _thread.Start();
        }

        public void Post(Action action) => _posted.Add(action);

        public override void Post(SendOrPostCallback d, object? state) => _posted.Add(() => d(state));

        public Task RunAsync(Func<Task> action)
        {
            var started = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
            Post(() => started.SetResult(action()));
            return started.Task.Unwrap();
        }

        public void Dispose()
        {
            _posted.CompleteAdding();
            _thread.Join();
            _posted.Dispose();
        }

        private void Run()
        {
            SetSynchronizationContext(this);
            foreach (var action in _posted.GetConsumingEnumerable())
            {
                action();
            }
        }
    }

    [Fact]
    public async Task Host_WhenAnotherComputerLeavesOutMore_OffersItThenFollowsItOnceAsked()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("cache");
        (await ana.UploadAsync("cache/a.txt")).Dispose();
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await using var desktop = Host(factory);
        await using var laptop = new SyncHost(new SyncPlaces(FileOf("../laptop/config"), FileOf("../laptop/data")), (_, _) => factory.Server.CreateHandler(), action => action(), NullLoggerFactory.Instance);
        await desktop.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        await laptop.ConnectAsync("https://localhost", "ana", FileOf("../laptop/files"), password, Token);
        await UntilAsync(() => new[] { desktop, laptop }.All(host => MainOf(host) is { Status.State: SyncState.UpToDate } link && link.Profile.ChoicesId != Guid.Empty));

        await desktop.ExcludeAsync(SyncProfile.DefaultName, ["cache"], [], new FilterChange([new ExclusionFilter(IsFolder: false, "*.tmp")], []));
        await UntilAsync(async () => (await laptop.ReadChoicesAsync(string.Empty, share: null, Token))?.Count(choices => !choices.IsEmpty) == 1);
        await laptop.KeepChoicesAsync(SyncProfile.DefaultName, default, hasSame: false);
        await UntilAsync(() => MainOf(laptop) is { Offers.Count: 1 });
        var offer = MainOf(laptop)?.Offers[0];
        var before = MainOf(laptop)?.Profile.ExcludedFolders.Count;
        await desktop.KeepChoicesAsync(SyncProfile.DefaultName, default, hasSame: true);
        await UntilAsync(async () => (await laptop.ReadChoicesAsync(string.Empty, share: null, Token))?.Any(choices => choices.IsCommon) == true);
        await laptop.KeepChoicesAsync(SyncProfile.DefaultName, default, hasSame: true);
        await UntilAsync(() => MainOf(laptop) is { Status.State: SyncState.UpToDate, Offers.Count: 0, Profile.ExcludedFolders.Count: 1 });

        (offer?.Excluded ?? []).Should().Equal("cache");
        (offer?.Filters ?? []).Should().ContainSingle().Which.Pattern.Should().Be("*.tmp");
        before.Should().Be(0, "nothing is applied before the user says so");
        (MainOf(laptop)?.Profile.Filters ?? []).Should().ContainSingle();
        File.Exists(FileOf("../laptop/files/cache/a.txt")).Should().BeTrue("leaving out more deletes nothing");
        (await ana.NamesAsync(string.Empty)).Should().Equal("cache");
    }

    [Fact]
    public async Task Host_WhenTheUserStopsFollowingDuringAnExchange_KeepsItsOwnList()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var held = new HeldRequests();
        await using var desktop = Host(factory);
        await using var laptop = HostWith(() => held.On(factory.Server.CreateHandler()), "../laptop");
        await desktop.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        await laptop.ConnectAsync("https://localhost", "ana", FileOf("../laptop/files"), password, Token);
        await desktop.ExcludeAsync(SyncProfile.DefaultName, ["cache"], []);
        await desktop.KeepChoicesAsync(SyncProfile.DefaultName, default, hasSame: true);
        await UntilAsync(async () => (await desktop.ReadChoicesAsync(string.Empty, share: null, Token))?.Any(choices => choices.IsCommon) == true);
        await UntilAsync(() => MainOf(laptop)?.Profile.Shared is not null);
        held.Hold(request => request.Method == HttpMethod.Get && IsAboutChoices(request));

        await laptop.KeepChoicesAsync(SyncProfile.DefaultName, default, hasSame: true);
        await held.Arrived.WaitAsync(TimeSpan.FromSeconds(30), Token);
        await laptop.KeepChoicesAsync(SyncProfile.DefaultName, default, hasSame: false);
        held.Release();
        await UntilAsync(() => MainOf(laptop) is { Offers.Count: 1 });

        (MainOf(laptop)?.Profile.ExcludedFolders ?? []).Should().BeEmpty();
        (MainOf(laptop)?.Profile.HasSameChoices).Should().BeFalse();
    }

    // Told after the link was removed, its list would be offered to the other computers for a year.
    [Fact]
    public async Task Host_WhenTheLinkIsRemovedWhileItTellsItsExclusions_TakesThemBack()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var held = new HeldRequests();
        await using var host = HostWith(() => held.On(factory.Server.CreateHandler()), "..");
        await host.ConnectAsync("https://localhost", "ana", Folder, password, Token);
        await UntilAsync(() => MainOf(host)?.Profile.Shared is not null);
        held.Hold(request => request.Method == HttpMethod.Put && IsAboutChoices(request));
        await host.KeepChoicesAsync(SyncProfile.DefaultName, default, hasSame: true);
        await held.Arrived.WaitAsync(TimeSpan.FromSeconds(30), Token);

        await host.DisconnectAsync();
        held.Release();
        await UntilAsync(() => Task.FromResult(held.Done(request => request.Method == HttpMethod.Delete && IsAboutChoices(request)) == 2));

        using var scope = factory.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().SyncChoices.CountAsync(Token)).Should().Be(0);
    }

    // What it had in common with the others was about the other folder.
    [Fact]
    public async Task Host_WhenTheLinkGoesToAnotherFolderOfTidhold_TakesTheListOfThatOne()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Work");
        await ana.CreateFolderAsync("Home");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await using var desktop = Host(factory);
        await using var laptop = HostWith(factory.Server.CreateHandler, "../laptop");
        await desktop.ConnectAsync("https://localhost", "ana", Folder, password, Token, "Home");
        await desktop.ExcludeAsync(SyncProfile.DefaultName, ["films"], []);
        await desktop.KeepChoicesAsync(SyncProfile.DefaultName, default, hasSame: true);
        await UntilAsync(async () => (await desktop.ReadChoicesAsync("Home", share: null, Token))?.Any(choices => choices.IsCommon) == true);
        await laptop.ConnectAsync("https://localhost", "ana", FileOf("../laptop/files"), password, Token, "Work");
        await laptop.ExcludeAsync(SyncProfile.DefaultName, ["private"], []);
        await laptop.KeepChoicesAsync(SyncProfile.DefaultName, default, hasSame: true);
        await UntilAsync(() => MainOf(laptop)?.Profile.Shared is { IsCommon: true });

        await laptop.ChangeAsync(SyncProfile.DefaultName, new FolderPair(FileOf("../laptop/files"), "Home", []), Token);

        await UntilAsync(() => MainOf(laptop)?.Profile.ExcludedFolders.Contains("films", StringComparer.Ordinal) == true);
        (MainOf(desktop)?.Profile.ExcludedFolders ?? []).Should().Contain("films");
    }

    private static bool IsAboutChoices(HttpRequestMessage request) => request.RequestUri?.AbsolutePath.Contains("/choices", StringComparison.Ordinal) == true;

    private SyncHost HostWith(Func<HttpMessageHandler> createHandler, string place) => new(
        new SyncPlaces(FileOf(place + "/config"), FileOf(place + "/data")), (_, _) => createHandler(), action => action(), NullLoggerFactory.Instance);

    /// <summary>Keeps some requests of a client from leaving, until they are released.</summary>
    private sealed class HeldRequests
    {
        private readonly ConcurrentQueue<HttpRequestMessage> _done = [];
        private readonly TaskCompletionSource _arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _goOn = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile Func<HttpRequestMessage, bool> _isHeld = _ => false;

        public Task Arrived => _arrived.Task;

        public void Hold(Func<HttpRequestMessage, bool> isHeld) => _isHeld = isHeld;

        public void Release() => _goOn.TrySetResult();

        public int Done(Func<HttpRequestMessage, bool> isCounted) => _done.Count(isCounted);

        public HttpMessageHandler On(HttpMessageHandler inner) => new Handler(this, inner);

        private sealed class Handler(HeldRequests held, HttpMessageHandler inner) : DelegatingHandler(inner)
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                if (held._isHeld(request))
                {
                    held._arrived.TrySetResult();
                    await held._goOn.Task.WaitAsync(cancellationToken);
                }

                var response = await base.SendAsync(request, cancellationToken);
                held._done.Enqueue(request);
                return response;
            }
        }
    }

    [Fact]
    public async Task Host_WhenTheUserTakesTheExclusionsOfAnotherComputer_NeverDownloadsWhatTheyLeaveOut()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("cache");
        (await ana.UploadAsync("a.txt")).Dispose();
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await using var host = Host(factory);
        var taken = new ComputerChoices(Guid.NewGuid(), "DESKTOP", IsCommon: false, DateTimeOffset.UtcNow.AddMinutes(1), ["cache"], []);

        await host.ConnectAsync("https://localhost", "ana", Folder, password, Token, taken: [taken]);
        await UntilAsync(() => MainOf(host) is { Status.State: SyncState.UpToDate } && File.Exists(FileOf("a.txt")));

        Directory.Exists(FileOf("cache")).Should().BeFalse();
        (MainOf(host)?.Profile.ChoicesSeenAt).Should().Be(taken.ChangedAt);
    }

    private static ISyncLink? MainOf(SyncHost host) => host.Links.Count > 0 ? host.Links[0] : null;

    private static IReadOnlyList<SyncChange> ChangesOf(SyncHost host) => MainOf(host)?.Changes ?? [];

    private sealed class SlowDeletions(HttpMessageHandler inner, TaskCompletionSource arrived, Task goOn) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Delete)
            {
                arrived.TrySetResult();
                await goOn.WaitAsync(cancellationToken);
            }

            return await base.SendAsync(request, cancellationToken);
        }
    }

    private SyncHost Host(TidholdServerFactory factory) => new(Places, (_, _) => factory.Server.CreateHandler(), action => action(), NullLoggerFactory.Instance);

    private string FileOf(string path) => Path.Combine([Folder, .. path.Split('/')]);

    private static Task UntilAsync(Func<bool> condition) => UntilAsync(() => Task.FromResult(condition()));

    private static async Task UntilAsync(Func<Task<bool>> condition)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        while (!await condition())
        {
            await Task.Delay(50, limit.Token);
        }
    }
}
