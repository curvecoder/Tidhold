extern alias desktop;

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
        (await host.BrowseAsync(string.Empty, Token)).Select(entry => entry.Name).Should().Contain("Pictures");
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
