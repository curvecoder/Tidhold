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
            await UntilAsync(() => File.Exists(FileOf("first.txt")) && host.Status?.State == SyncState.UpToDate);
            host.Changes.Should().ContainSingle(change => change.Path.Equals("first.txt", StringComparison.Ordinal));

            await host.PauseAsync();
            (await ana.UploadAsync("second.txt")).Dispose();
            host.Status.Should().BeNull();
            File.Exists(FileOf("second.txt")).Should().BeFalse();

            await host.ResumeAsync();
            await UntilAsync(() => File.Exists(FileOf("second.txt")));
        }

        await using var next = Host(factory);
        await next.StartAsync(Token);
        await UntilAsync(() => next.Status?.State == SyncState.UpToDate);
        next.Profile.Should().NotBeNull();
        next.Changes.Should().HaveCount(2, "the last changes are remembered");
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
        await UntilAsync(() => host.Changes.Any(change => string.Equals(change.Path, "photos/a.txt", StringComparison.Ordinal)) && host.TopFolders.Contains("photos", StringComparer.Ordinal));

        var elsewhere = Path.Combine(_place.FullName, "elsewhere");
        (await host.MoveStateAsync(elsewhere, Token)).Should().BeNull();
        await host.ExcludeAsync(["photos"]);
        File.Delete(FileOf("photos/a.txt"));
        await File.WriteAllTextAsync(FileOf("b.txt"), "two", Token);
        await UntilAsync(() => host.Changes.Any(change => string.Equals(change.Path, "b.txt", StringComparison.Ordinal)));

        host.StateFolder.Should().Be(elsewhere);
        Directory.Exists(Path.Combine(elsewhere, SyncProfile.DefaultName)).Should().BeTrue();
        (await ana.NamesAsync("photos")).Should().Equal("a.txt");
        (host.Profile?.ExcludedFolders ?? []).Should().Equal("photos");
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
        await UntilAsync(() => host.Status?.State == SyncState.UpToDate);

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
            await UntilAsync(() => host.Status?.State == SyncState.UpToDate);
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

    private SyncHost Host(TidholdServerFactory factory) => new(Places, (_, _) => factory.Server.CreateHandler(), action => action(), NullLoggerFactory.Instance);

    private string FileOf(string path) => Path.Combine([Folder, .. path.Split('/')]);

    private static async Task UntilAsync(Func<bool> condition)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        while (!condition())
        {
            await Task.Delay(50, limit.Token);
        }
    }
}
