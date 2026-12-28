extern alias desktop;

using System.Collections.Concurrent;
using AwesomeAssertions;
using desktop::Tidhold.Sync.Desktop.Link;
using Microsoft.Extensions.Logging.Abstractions;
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

        stopped.Should().NotContain(name => !string.Equals(name, added, StringComparison.Ordinal), "their comparison would start again from the beginning");
    }

    [Fact]
    public async Task Host_WhenAFolderIsRefused_StopsNoOther()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await using var host = await HostWithTwoFoldersAsync(factory, ana, string.Empty);
        var stopped = StoppedLinksOf(host);

        ((await host.AddAsync(new FolderPair(Path.Combine(_place.FullName, "music"), "Pictures", []), Token))?.Kind).Should().Be(LinkProblemKind.RemoteFolderShared);

        stopped.Should().BeEmpty();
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

        stopped.Should().Equal(SyncProfile.DefaultName);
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

        stopped.Should().Equal(SyncProfile.DefaultName);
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
    private static HashSet<string> StoppedLinksOf(SyncHost host)
    {
        var stopped = new HashSet<string>(StringComparer.Ordinal);
        var known = host.Links.Select(link => link.Name).ToHashSet(StringComparer.Ordinal);
        host.Updated += (_, _) => stopped.UnionWith(host.Links.Where(link => known.Contains(link.Name) && link.Settled is null).Select(link => link.Name));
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

    private static ISyncLink? MainOf(SyncHost host) => host.Links.Count > 0 ? host.Links[0] : null;

    private static IReadOnlyList<SyncChange> ChangesOf(SyncHost host) => MainOf(host)?.Changes ?? [];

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
