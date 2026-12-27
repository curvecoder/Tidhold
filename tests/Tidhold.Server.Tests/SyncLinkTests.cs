using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Tidhold.Sync;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Remote;
using Tidhold.Sync.State;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>What the desktop application asks of the engine, against the real server (ADR 0059).</summary>
public sealed class SyncLinkTests : IDisposable
{
    private readonly DirectoryInfo _place = Directory.CreateTempSubdirectory("tidhold-sync-link-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Folder => Path.Combine(_place.FullName, "files");

    private SyncPlaces Places => new(Path.Combine(_place.FullName, "config"), Path.Combine(_place.FullName, "data"));

    public void Dispose() => _place.Delete(recursive: true);

    [Theory]
    [InlineData(1_000_000)]
    [InlineData(65_536)]
    public async Task Transfers_WhenAFileGoesBothWays_CountEachByteOnce(int partsFrom)
    {
        const int Length = 200_000;
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        using var database = new SyncDatabase(Path.Combine(_place.FullName, "sync.db"));
        var meter = new CountingMeter();
        using var server = new HttpSyncServer(factory.Server.CreateHandler(), new Uri("https://localhost/"), "ana", password, new SyncSettings { PartsFromBytes = partsFrom }, database, meter);
        var source = Path.Combine(_place.FullName, "source.bin");
        await File.WriteAllBytesAsync(source, new byte[Length], Token);

        var tag = await server.UploadAsync("a.bin", new FileInfo(source), string.Empty, Token) ?? throw new InvalidOperationException("The server refused the file.");
        var sent = meter.Moved;
        await server.DownloadAsync("a.bin", tag, Path.Combine(_place.FullName, "target.bin"), Token);

        sent.Should().Be(Length);
        (meter.Moved - sent).Should().Be(Length);
    }

    [Fact]
    public async Task Link_WhenSynchronised_TellsItsChangesAndRemembersThem()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var linker = Linker(factory);
        (await linker.ConnectAsync("main", "https://localhost", "ana", Folder, () => password, Token)).Problem.Should().BeNull();
        await File.WriteAllTextAsync(Path.Combine(Folder, "a.txt"), "one", Token);
        var told = new List<string>();
        using (var session = await OpenAsync(linker))
        {
            session.OnChange = change => told.Add(change.Path);
            await session.Runner.RunOnceAsync(Token);
        }

        using var next = await OpenAsync(linker);

        told.Should().Equal("a.txt");
        next.RecentChanges.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Action = SyncAction.Upload, Path = "a.txt" });
    }

    [Fact]
    public async Task ChangePassword_WhenTheNewOneIsRefused_KeepsTheOldOne()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var linker = Linker(factory);
        await linker.ConnectAsync("main", "https://localhost", "ana", Folder, () => password, Token);

        var refused = () => linker.ChangePasswordAsync("main", "wrong", Token);

        (await refused.Should().ThrowAsync<ServerUnavailableException>()).Which.Problem.Should().Be(ServerProblem.SignInRefused);
        using var session = await OpenAsync(linker);
        (await session.OpensSameSpaceAsync(Token)).Should().BeTrue();
    }

    [Fact]
    public async Task ChangePassword_WhenTheNewOneOpensAnotherFolder_RefusesIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Docs");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        using var answer = await RequestFolderPasswordAsync(ana, "Docs", "Docs");
        var narrower = (await answer.ReadJsonAsync(Token)).GetProperty("password").GetString() ?? string.Empty;
        var linker = Linker(factory);
        await linker.ConnectAsync("main", "https://localhost", "ana", Folder, () => password, Token);

        (await linker.ChangePasswordAsync("main", narrower, Token)).Should().NotBeNull("its paths are not those of the files already here");

        (await linker.ChangePasswordAsync("main", (await CreateAppPasswordAsync(ana, "PC again")).Password, Token)).Should().BeNull();
    }

    [Fact]
    public async Task Disconnect_WhenTheUserPutFilesInTheState_LeavesThem()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var linker = Linker(factory);
        await linker.ConnectAsync("main", "https://localhost", "ana", Folder, () => password, Token);
        var mine = Path.Combine(Places.StateFolder("main"), "mine", "a.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(mine) ?? string.Empty);
        await File.WriteAllTextAsync(mine, "mine", Token);

        (await linker.DisconnectAsync("main", Token)).Problem.Should().BeNull();

        File.Exists(mine).Should().BeTrue();
        Directory.EnumerateFiles(Places.StateFolder("main")).Should().BeEmpty();
    }

    [Fact]
    public async Task Open_WhenTheStateIsDamaged_ReleasesIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        var linker = Linker(factory);
        await linker.ConnectAsync("main", "https://localhost", "ana", Folder, () => password, Token);
        await File.WriteAllTextAsync(Path.Combine(Places.StateFolder("main"), "sync.db"), new string('x', 5000), Token);

        await linker.Invoking(link => link.OpenAsync("main", _ => { }, Token)).Should().ThrowAsync<Microsoft.Data.Sqlite.SqliteException>();

        (await linker.DisconnectAsync("main", Token)).Problem.Should().BeNull("the link is not held by the failed start");
    }

    private static async Task<SyncSession> OpenAsync(ProfileLinker linker) =>
        (await linker.OpenAsync("main", _ => { }, Token)).Session ?? throw new InvalidOperationException("The link did not open.");

    private ProfileLinker Linker(TidholdServerFactory factory) =>
        new(Places, new SyncSettings { SettleTime = TimeSpan.Zero }, _ => factory.Server.CreateHandler(), NullLoggerFactory.Instance);

    private sealed class CountingMeter : ITransferMeter
    {
        public long Moved { get; private set; }

        public void Add(long bytes) => Moved += bytes;

        public void Skip(long bytes) => Moved += bytes;

        public Task WaitAsync(TimeSpan time, CancellationToken cancellationToken) => Task.Delay(time, cancellationToken);
    }
}
