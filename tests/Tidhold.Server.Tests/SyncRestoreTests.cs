extern alias desktop;

using System.Collections.Concurrent;
using System.Text;
using AwesomeAssertions;
using desktop::Tidhold.Sync.Desktop.Link;
using Microsoft.Extensions.Logging.Abstractions;
using Tidhold.Sync.Local;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Remote;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>A computer that was installed anew finds its folders and settings again, against the real server (ADR 0082).</summary>
public sealed class SyncRestoreTests : IDisposable
{
    private const string Address = "https://localhost";

    private readonly DirectoryInfo _place = Directory.CreateTempSubdirectory("tidhold-sync-restore-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _place.Delete(recursive: true);

    [Fact]
    public async Task Restore_WhenTheComputerIsInstalledAnew_FindsFoldersExclusionsAndSettings()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Photos");
        (await ana.UploadAsync("first.txt")).Dispose();
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var sent = new ConcurrentQueue<string>();
        await using (var former = Host("former", _ => new SentBodies(factory.Server.CreateHandler(), sent)))
        {
            (await former.ConnectAsync(Address, "ana", PlaceOf("former/files"), password, Token)).Should().BeNull();
            (await former.AddAsync(new FolderPair(PlaceOf("former/photos"), "Photos", []) { Excluded = ["Drafts"], Filters = new FilterChange([new ExclusionFilter(IsFolder: false, "*.tmp")], []) }, Token)).Should().BeNull();
            (await former.LimitDeletionsAsync(120, 30)).Should().BeNull();
            await UntilAsync(async () => (await ComputersAsync(former, password)) is [{ Folders.Count: 2, Settings.MaximumDeletions: 120 }]);
        }

        await using var anew = Host("anew", _ => factory.Server.CreateHandler());
        var saved = (await ComputersAsync(anew, password)).Should().ContainSingle().Subject;
        var folders = saved.Folders.Select(folder => folder with { Folder = (folder.Folder ?? string.Empty).Replace("former", "anew", StringComparison.Ordinal) }).ToList();
        var (problem, left) = await anew.RestoreAsync(Address, "ana", password, folders, saved.Settings, Token);

        (problem, left.Count).Should().Be((null, 0));
        anew.Links.Select(link => link.Profile.RemoteFolder).Should().BeEquivalentTo(string.Empty, "Photos");
        var photos = anew.Links.Single(link => link.Profile.RemoteFolder.Length > 0).Profile;
        photos.ExcludedFolders.Should().Equal("Drafts");
        photos.Filters.Should().Equal(new ExclusionFilter(IsFolder: false, "*.tmp"));
        (anew.Settings.MaximumDeletions, anew.Settings.MaximumDeletedPercent).Should().Be((120, 30));
        await UntilAsync(() => Task.FromResult(File.Exists(PlaceOf("anew/files/first.txt"))));
        sent.Should().NotBeEmpty().And.NotContain(text => text.Contains(password, StringComparison.Ordinal), "the password never leaves the computer in what Tidhold keeps");
    }

    // The former list stays on the server: a folder left aside today can still be found tomorrow.
    [Fact]
    public async Task Restore_WhenOneFolderCannotBeLinked_LinksTheOthersAndKeepsTheFormerList()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Photos");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await using (var former = Host("former", _ => factory.Server.CreateHandler()))
        {
            (await former.ConnectAsync(Address, "ana", PlaceOf("former/files"), password, Token)).Should().BeNull();
            (await former.AddAsync(new FolderPair(PlaceOf("former/photos"), "Photos", []), Token)).Should().BeNull();
            await UntilAsync(async () => (await ComputersAsync(former, password)) is [{ Folders.Count: 2 }]);
        }

        await using var anew = Host("anew", _ => factory.Server.CreateHandler());
        var (problem, left) = await anew.RestoreAsync(Address, "ana", password, [new SavedFolder("not a full path", string.Empty), new SavedFolder(PlaceOf("anew/photos"), "Photos")], null, Token);

        problem.Should().BeNull();
        (left.Should().ContainSingle().Subject.Problem?.Kind).Should().Be(LinkProblemKind.FolderMissing);
        anew.Links.Should().ContainSingle().Which.Profile.RemoteFolder.Should().Be("Photos");
        await UntilAsync(async () => (await ComputersAsync(anew, password)).Count == 2);
        (await ComputersAsync(anew, password)).Should().Contain(computer => computer.Folders.Count == 2);
    }

    [Fact]
    public async Task Restore_WhenNoFolderCanBeLinked_LeavesTheComputerAsItWas()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await using var host = Host("anew", _ => factory.Server.CreateHandler());

        var (problem, left) = await host.RestoreAsync(Address, "ana", password, [new SavedFolder("not a full path", string.Empty), new SavedFolder(PlaceOf("anew/team"), string.Empty) { Share = Guid.NewGuid(), ShareLabel = "Team (ben)" }], new SavedSettings(MaximumDeletions: 7), Token);

        problem.Should().BeNull();
        left.Select(folder => folder.Problem?.Kind).Should().Equal(LinkProblemKind.FolderMissing, LinkProblemKind.ShareNotFound);
        (host.Profile, host.Links.Count, host.Settings.MaximumDeletions).Should().Be((null, 0, 500));
        (await host.ConnectAsync(Address, "ana", PlaceOf("anew/files"), password, Token)).Should().BeNull("nothing of the failed try is in the way");
    }

    [Fact]
    public async Task Restore_WhenThePasswordIsWrong_LinksNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await using var host = Host("anew", _ => factory.Server.CreateHandler());

        var restoring = () => host.RestoreAsync(Address, "ana", "wrong", [new SavedFolder(PlaceOf("anew/files"), string.Empty)], null, Token);

        await restoring.Should().ThrowAsync<ServerUnavailableException>();
        host.Profile.Should().BeNull();
    }

    [Fact]
    public async Task KeepComputer_WhenTheUserSwitchesItOff_DeletesWhatTidholdHas()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await using var host = Host("former", _ => factory.Server.CreateHandler());
        (await host.ConnectAsync(Address, "ana", PlaceOf("former/files"), password, Token)).Should().BeNull();
        await UntilAsync(() => Task.FromResult(host.IsSaved == true));

        await host.KeepComputerAsync(isKept: false);
        await UntilAsync(async () => (await ComputersAsync(host, password)).Count == 0);
        await UntilAsync(() => Task.FromResult(host.IsSaved is null));
        await host.KeepComputerAsync(isKept: true);

        await UntilAsync(async () => (await ComputersAsync(host, password)).Count == 1);
    }

    // The main link may follow one folder, and an added one a folder below it. Added both, they would refuse each other.
    [Fact]
    public async Task Restore_WhenTheMainFolderHoldsAnotherLinkedOne_LinksBoth()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Work");
        await ana.CreateFolderAsync("Work/Photos");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        IReadOnlyList<SavedFolder> folders;
        await using (var former = Host("former", _ => factory.Server.CreateHandler()))
        {
            (await former.ConnectAsync(Address, "ana", PlaceOf("former/work"), password, Token, "Work")).Should().BeNull();
            (await former.AddAsync(new FolderPair(PlaceOf("former/photos"), "Work/Photos", []), Token)).Should().BeNull();
            await UntilAsync(async () => (await ComputersAsync(former, password)) is [{ Folders.Count: 2 }]);
            folders = (await ComputersAsync(former, password))[0].Folders;
        }

        await using var anew = Host("anew", _ => factory.Server.CreateHandler());
        var (_, left) = await anew.RestoreAsync(Address, "ana", password, [.. folders.Reverse()], null, Token);

        left.Should().BeEmpty();
        anew.Links.Select(link => link.Profile.RemoteFolder).Should().Equal("Work", "Work/Photos");
    }

    // Whatever the server holds, the window must go on.
    [Fact]
    public async Task ReadComputers_WhenWhatTidholdHasIsIncomplete_LeavesOutWhatIsMissing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        using var client = Client(factory, "ana", password);
        using var body = new StringContent(
            """{"name":"PC","content":{"folders":[null,{"folder":"C:/a","filters":[null,{"isFolder":false},{"isFolder":true,"pattern":"bin"}],"excluded":[null,"x"]}]}}""", Encoding.UTF8, "application/json");
        (await client.PutAsync(new Uri($"/dav-sync/computers/{Guid.NewGuid()}", UriKind.Relative), body, Token)).EnsureSuccessStatusCode();
        await using var host = Host("anew", _ => factory.Server.CreateHandler());

        var folder = (await ComputersAsync(host, password)).Should().ContainSingle().Subject.Folders.Should().ContainSingle().Subject;

        folder.Filters.Should().Equal(new ExclusionFilter(IsFolder: true, "bin"));
        folder.Excluded.Should().Equal("x");
    }

    [Fact]
    public async Task Restore_WhenAPathCannotExist_TellsItAndLinksTheOthers()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Photos");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await using var host = Host("anew", _ => factory.Server.CreateHandler());

        var (_, left) = await host.RestoreAsync(Address, "ana", password, [new SavedFolder(PlaceOf("anew/files") + "\0x", string.Empty), new SavedFolder(PlaceOf("anew/photos"), "Photos")], null, Token);

        (left.Should().ContainSingle().Subject.Problem?.Kind).Should().Be(LinkProblemKind.FolderMissing);
        host.Links.Should().ContainSingle();
    }

    [Fact]
    public async Task KeepComputer_WhenSwitchedOffWhilePaused_DeletesItAllTheSame()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await using var host = Host("former", _ => factory.Server.CreateHandler());
        (await host.ConnectAsync(Address, "ana", PlaceOf("former/files"), password, Token)).Should().BeNull();
        await UntilAsync(() => Task.FromResult(host.IsSaved == true));

        await host.PauseAsync();
        await host.KeepComputerAsync(isKept: false);

        await UntilAsync(async () => (await ComputersAsync(host, password)).Count == 0);
        await UntilAsync(() => Task.FromResult(host.IsSaved is null));
    }

    // Held during the request, every button of the window would wait for a server that does not answer.
    [Fact]
    public async Task KeepComputer_WhenTheServerDoesNotAnswer_LeavesTheWindowUsableAndSaysItIsStillThere()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var (arrived, goOn) = (new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        await using var host = Host("former", _ => new FailedDeletion(factory.Server.CreateHandler(), arrived, goOn.Task));
        (await host.ConnectAsync(Address, "ana", PlaceOf("former/files"), password, Token)).Should().BeNull();
        await UntilAsync(() => Task.FromResult(host.IsSaved == true));

        await host.KeepComputerAsync(isKept: false);
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        var pausing = host.PauseAsync();
        var isUsable = await Task.WhenAny(pausing, Task.Delay(TimeSpan.FromSeconds(10), Token)) == pausing;
        goOn.SetResult();
        await pausing;

        isUsable.Should().BeTrue();
        await UntilAsync(() => Task.FromResult(host.IsSaved == false));
    }

    [Fact]
    public async Task Disconnect_WhenAnotherAccountMayFollow_ForgetsWhenTheFormerWasSaved()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await using var host = Host("former", _ => factory.Server.CreateHandler());
        (await host.ConnectAsync(Address, "ana", PlaceOf("former/files"), password, Token)).Should().BeNull();
        await UntilAsync(() => Task.FromResult(host.SavedAt is not null));

        (await host.DisconnectAsync()).Should().BeNull();

        (host.SavedAt, host.IsSaved).Should().Be((null, null));
        (await ComputersAsync(host, password)).Should().ContainSingle("many disconnect just before they install the system anew");
    }

    // The main folder follows all the files. Without the others, it would download theirs, and send what stands at their place.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Restore_WhenAFolderIsNotLinked_KeepsItOutOfTheMainOne(bool isChosen)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Photos");
        await ana.CreateFolderAsync("Music");
        (await ana.UploadAsync("Photos/a.txt")).Dispose();
        (await ana.UploadAsync("zz.txt")).Dispose();
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await using var host = Host("anew", _ => factory.Server.CreateHandler());
        var photos = new SavedFolder(isChosen ? "not a full path" : PlaceOf("anew/files/pics"), "Photos");
        IReadOnlyList<SavedFolder> taken = [new SavedFolder(PlaceOf("anew/files"), string.Empty) { IsMain = true, Excluded = ["Old"] }, new SavedFolder(PlaceOf("anew/music"), "Music")];

        var (_, left) = await host.RestoreAsync(Address, "ana", password, isChosen ? [.. taken, photos] : taken, null, Token, isChosen ? [] : [photos]);

        left.Count.Should().Be(isChosen ? 1 : 0);
        var main = host.Links.Single(link => link.Profile.RemoteFolder.Length == 0).Profile;
        main.ExcludedFolders.Should().BeEquivalentTo(isChosen ? ["Old", "Photos"] : ["Old", "Photos", "pics"], "what is linked is left to its own link, and is no choice of the user");
        await UntilAsync(() => Task.FromResult(File.Exists(PlaceOf("anew/files/zz.txt"))));
        Directory.Exists(PlaceOf("anew/files/Photos")).Should().BeFalse();
    }

    // The limits of deletions protect the files: a folder that runs without them would be less safe than the user was told.
    [Fact]
    public async Task Restore_WhenGivenUpAfterAFolderWasLinked_TakesTheSettingsAllTheSame()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Photos");
        await ana.CreateFolderAsync("Music");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        using var given = new CancellationTokenSource();
        await using var host = Host("anew", _ => new GivesUp(factory.Server.CreateHandler(), "/Music", given));

        var restoring = () => host.RestoreAsync(
            Address, "ana", password, [new SavedFolder(PlaceOf("anew/photos"), "Photos"), new SavedFolder(PlaceOf("anew/music"), "Music")], new SavedSettings(MaximumDeletions: 7, MaximumDeletedPercent: 3), given.Token);

        await restoring.Should().ThrowAsync<OperationCanceledException>();
        (host.Links.Count, host.Settings.MaximumDeletions, host.Settings.MaximumDeletedPercent).Should().Be((1, 7, 3));
    }

    [Fact]
    public async Task Restore_WhenTheSettingsCannotBeWritten_TellsIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var file = new SyncPlaces(PlaceOf("anew/config"), PlaceOf("anew/data")).SettingsFile;
        Directory.CreateDirectory(file);
        await using var host = Host("anew", _ => factory.Server.CreateHandler());

        var (_, left) = await host.RestoreAsync(Address, "ana", password, [new SavedFolder(PlaceOf("anew/files"), string.Empty)], new SavedSettings(MaximumDeletions: 7), Token);

        host.Links.Should().ContainSingle();
        left.Should().ContainSingle().Which.Folder.Should().Be(file);
    }

    [Fact]
    public async Task Restore_WhenTheMainFolderChangedCase_LinksTheOneTidholdHas()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("work");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        await using var host = Host("anew", _ => factory.Server.CreateHandler());

        await host.RestoreAsync(Address, "ana", password, [new SavedFolder(PlaceOf("anew/work"), "Work") { IsMain = true, Excluded = ["/a//b/"], Filters = [new ExclusionFilter(IsFolder: true, "x\\y/")] }], null, Token);

        var profile = host.Links.Should().ContainSingle().Subject.Profile;
        profile.RemoteFolder.Should().Be("work");
        profile.ExcludedFolders.Should().Equal("a/b");
        profile.Filters.Should().Equal(new ExclusionFilter(IsFolder: true, "x/y"));
    }

    // The switch and the disconnection both come while the last backup is on its way.
    [Fact]
    public async Task KeepComputer_WhenSwitchedOffAndDisconnectedDuringTheBackup_LeavesNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var (arrived, goOn) = (new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        await using var host = Host("former", _ => new HeldBackup(factory.Server.CreateHandler(), arrived, goOn.Task));
        (await host.ConnectAsync(Address, "ana", PlaceOf("former/files"), password, Token)).Should().BeNull();
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        await host.KeepComputerAsync(isKept: false);
        (await host.DisconnectAsync()).Should().BeNull();
        goOn.SetResult();

        await UntilAsync(async () => HeldBackup.Answered > 0 && (await ComputersAsync(host, password)).Count == 0);
        (host.SavedAt, host.IsSaved).Should().Be((null, null));
    }

    private static async Task<IReadOnlyList<SavedComputer>> ComputersAsync(SyncHost host, string password) =>
        (await host.ReadComputersAsync(Address, "ana", password, Token)).Computers ?? [];

    private static async Task UntilAsync(Func<Task<bool>> condition)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        while (!await condition())
        {
            await Task.Delay(50, limit.Token);
        }
    }

    private string PlaceOf(string path) => Path.GetFullPath(Path.Combine(_place.FullName, path));

    private SyncHost Host(string computer, Func<Uri, HttpMessageHandler> connect) =>
        new(new SyncPlaces(PlaceOf($"{computer}/config"), PlaceOf($"{computer}/data")), (_, server) => connect(server), action => action(), NullLoggerFactory.Instance);

    private sealed class FailedDeletion(HttpMessageHandler inner, TaskCompletionSource arrived, Task goOn) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Delete && request.RequestUri?.AbsolutePath.Contains("/computers/", StringComparison.Ordinal) == true)
            {
                arrived.TrySetResult();
                await goOn.WaitAsync(cancellationToken);
                throw new HttpRequestException("The network is gone.");
            }

            return await base.SendAsync(request, cancellationToken);
        }
    }

    private sealed class HeldBackup(HttpMessageHandler inner, TaskCompletionSource arrived, Task goOn) : DelegatingHandler(inner)
    {
        private static int _answered;

        /// <summary>Backups the server took.</summary>
        public static int Answered => Volatile.Read(ref _answered);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method != HttpMethod.Put || request.RequestUri?.AbsolutePath.Contains("/computers/", StringComparison.Ordinal) != true)
            {
                return await base.SendAsync(request, cancellationToken);
            }

            arrived.TrySetResult();
            await goOn.WaitAsync(cancellationToken);
            var answer = await base.SendAsync(request, cancellationToken);
            Interlocked.Increment(ref _answered);
            return answer;
        }
    }

    private sealed class GivesUp(HttpMessageHandler inner, string path, CancellationTokenSource given) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri?.AbsolutePath.EndsWith(path, StringComparison.Ordinal) == true)
            {
                await given.CancelAsync();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return await base.SendAsync(request, cancellationToken);
        }
    }

    private sealed class SentBodies(HttpMessageHandler inner, ConcurrentQueue<string> texts) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is { } content && request.RequestUri?.AbsolutePath.Contains("/computers/", StringComparison.Ordinal) == true)
            {
                texts.Enqueue(Encoding.UTF8.GetString(await content.ReadAsByteArrayAsync(cancellationToken)));
            }

            return await base.SendAsync(request, cancellationToken);
        }
    }
}
