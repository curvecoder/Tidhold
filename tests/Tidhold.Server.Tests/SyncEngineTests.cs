using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Tidhold.Server.Data;
using Tidhold.Sync;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;
using Tidhold.Sync.State;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>The synchronisation engine on real folders, against the real server (ADR 0059).</summary>
public sealed class SyncEngineTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rounds_WhenFilesAreMadeOnBothSides_BringThemToBoth()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var first = await Computer.ConnectAsync(factory, ana, "PC1");
        using var second = await Computer.ConnectAsync(factory, ana, "PC2");
        var date = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        first.Write("été/note à lire.txt", "one", date);
        second.Write("b.txt", "two");

        await SettleAsync(first, second);

        first.Read().Should().BeEquivalentTo(second.Read()).And.BeEquivalentTo(new Dictionary<string, string>(StringComparer.Ordinal) { ["été/note à lire.txt"] = "one", ["b.txt"] = "two" });
        File.GetLastWriteTimeUtc(second.PathOf("été/note à lire.txt")).Should().Be(date, "a copy keeps the date of the original");
    }

    [Fact]
    public async Task Rounds_WhenAFileIsEditedOrDeletedOnOneSide_FollowIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var first = await Computer.ConnectAsync(factory, ana, "PC1");
        using var second = await Computer.ConnectAsync(factory, ana, "PC2");
        first.Write("a.txt", "one");
        first.Write("f/b.txt", "two");
        await SettleAsync(first, second);

        second.Write("a.txt", "changed");
        Directory.Delete(first.PathOf("f"), recursive: true);
        await SettleAsync(first, second);

        first.Read().Should().BeEquivalentTo(second.Read()).And.BeEquivalentTo(new Dictionary<string, string>(StringComparer.Ordinal) { ["a.txt"] = "changed" });
        Directory.Exists(second.PathOf("f")).Should().BeFalse();
        second.ReadTrash().Should().Contain("two", "a deletion made elsewhere is kept in the trash of the folder");
        first.ReadTrash().Should().Contain("one", "so is a replaced content");
    }

    [Fact]
    public async Task Rounds_WhenBothSidesEditTheSameFile_KeepBothVersions()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var first = await Computer.ConnectAsync(factory, ana, "PC1");
        using var second = await Computer.ConnectAsync(factory, ana, "PC2");
        first.Write("a.txt", "one");
        await SettleAsync(first, second);

        first.Write("a.txt", "from the first");
        second.Write("a.txt", "from the second");
        await SettleAsync(first, second);

        first.Read().Should().BeEquivalentTo(second.Read());
        first.Read().Values.Should().BeEquivalentTo("from the first", "from the second");
        first.Read().Keys.Should().ContainSingle(name => name.StartsWith("a (conflict PC2 ", StringComparison.Ordinal) && name.EndsWith(").txt", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Rounds_WhenTheSameFileIsOnBothSidesFirst_AgreeWithoutACopy()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var first = await Computer.ConnectAsync(factory, ana, "PC1");
        using var second = await Computer.ConnectAsync(factory, ana, "PC2");
        first.Write("a.txt", "one");
        second.Write("a.txt", "one");

        await SettleAsync(first, second);

        second.Read().Should().ContainSingle().Which.Key.Should().Be("a.txt");
    }

    // Two disks that were copies of each other before Tidhold: nothing of them goes through the network again.
    [Theory]
    [InlineData(200000, true)]
    [InlineData(65536, true)]
    [InlineData(200000, false)]
    public async Task Rounds_WhenBothSidesHadTheSameLongFileFirst_CompareItWithoutADownload(int length, bool isSame)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Sync:MaximumPartBytes"] = "65536" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var downloads = new DownloadCounter();
        using var first = await Computer.ConnectAsync(factory, ana, "PC1");
        using var second = await Computer.ConnectAsync(factory, ana, "PC2", downloads: downloads);
        var content = new string('a', length);
        first.Write("Films/a.txt", content);
        await SettleAsync(first);
        second.Write("Films/a.txt", isSame ? content : content[..^1] + "b");

        await SettleAsync(second);

        downloads.Count.Should().Be(isSame ? 0 : 1);
        second.Read().Should().HaveCount(isSame ? 1 : 2);
    }

    [Fact]
    public async Task Round_WhenTheFolderLostItsDisk_DeletesNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var first = await Computer.ConnectAsync(factory, ana, "PC1");
        first.Write("a.txt", "one");
        await SettleAsync(first);

        Directory.Delete(first.Folder, recursive: true);
        Directory.CreateDirectory(first.Folder);
        var round = () => first.RoundAsync();

        await round.Should().ThrowAsync<FolderUnavailableException>();
        (await ana.NamesAsync(string.Empty)).Should().Equal("a.txt");
    }

    [Fact]
    public async Task Round_WhenManyFilesDisappear_WaitsForAnAgreement()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var first = await Computer.ConnectAsync(factory, ana, "PC1");
        for (var number = 0; number < 12; number++)
        {
            first.Write($"{number}.txt", "content");
        }

        await SettleAsync(first);
        foreach (var file in Directory.EnumerateFiles(first.Folder))
        {
            File.Delete(file);
        }

        var stopped = await first.RoundAsync();
        var kept = await ana.NamesAsync(string.Empty);
        var agreed = await first.RoundAsync(mayDeleteMany: true);

        stopped.NeedsAgreement.Should().Be(12);
        kept.Should().HaveCount(12);
        agreed.Done.Should().Be(12);
        (await ana.NamesAsync(string.Empty)).Should().BeEmpty();
    }

    [Fact]
    public async Task Rounds_WhenTheServerForgotTheJournal_BringBackRatherThanDelete()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var first = await Computer.ConnectAsync(factory, ana, "PC1");
        first.Write("a.txt", "one");
        first.Write("b.txt", "two");
        await SettleAsync(first);

        // As after a restored backup: the file is not there, and neither is the line the client last read.
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().FileChanges.ExecuteDeleteAsync(Token);
        }

        File.Delete(Directory.EnumerateFiles(factory.DataDirectory, "a.txt", SearchOption.AllDirectories).Single());
        await SettleAsync(first);

        first.Read().Should().ContainKey("a.txt").And.ContainKey("b.txt");
        (await ana.NamesAsync(string.Empty)).Should().BeEquivalentTo("a.txt", "b.txt");
    }

    [Fact]
    public async Task Rounds_WhenAFolderIsRenamed_KeepTheVersionsOfItsFiles()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var first = await Computer.ConnectAsync(factory, ana, "PC1");
        using var second = await Computer.ConnectAsync(factory, ana, "PC2");
        first.Write("f/a.txt", "version one");
        await SettleAsync(first, second);
        first.Write("f/a.txt", "version number two");
        await SettleAsync(first, second);

        Directory.Move(first.PathOf("f"), first.PathOf("g"));
        await SettleAsync(first, second);

        using var scope = factory.Services.CreateScope();
        var versions = await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().FileVersions.Select(version => version.Path).ToListAsync(Token);
        versions.Should().Equal("g/a.txt");
        second.Read().Should().BeEquivalentTo(first.Read()).And.ContainKey("g/a.txt");
    }

    [Fact]
    public async Task Rounds_WhenTheServerIsRestoredToBeforeAnUpload_SendItAgain()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var first = await Computer.ConnectAsync(factory, ana, "PC1");
        first.Write("a.txt", "one");
        await SettleAsync(first);
        long last;
        using (var scope = factory.Services.CreateScope())
        {
            last = await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().FileChanges.MaxAsync(change => change.Id, Token);
        }

        first.Write("b.txt", "two");
        await first.RoundAsync();
        using (var scope = factory.Services.CreateScope())
        {
            // The whole machine is put back as it was: the cursor of the client is the last line of the journal.
            await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().FileChanges.Where(change => change.Id > last).ExecuteDeleteAsync(Token);
        }

        File.Delete(Directory.EnumerateFiles(factory.DataDirectory, "b.txt", SearchOption.AllDirectories).Single());
        await SettleAsync(first);

        first.Read().Should().ContainKey("b.txt");
        (await ana.NamesAsync(string.Empty)).Should().BeEquivalentTo("a.txt", "b.txt");
    }

    [Theory]
    [InlineData(100_000)]
    [InlineData(1_000_000)]
    public async Task Rounds_WhenAFileIsLarge_SendItInParts(int length)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var settings = new SyncSettings { SettleTime = TimeSpan.Zero, PartsFromBytes = 65_536 };
        using var first = await Computer.ConnectAsync(factory, ana, "PC1", settings);
        using var second = await Computer.ConnectAsync(factory, ana, "PC2", settings);
        var content = string.Concat(Enumerable.Range(0, length / 10).Select(number => $"{number:D10}"));
        first.Write("film.mkv", content);

        await SettleAsync(first, second);

        second.Read()["film.mkv"].Should().Be(content);
    }

    [Fact]
    public async Task Round_WhenThePasswordIsRevoked_SaysSo()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var first = await Computer.ConnectAsync(factory, ana, "PC1", password: "not-the-password");
        var round = () => first.RoundAsync();

        (await round.Should().ThrowAsync<ServerUnavailableException>()).Which.Problem.Should().Be(ServerProblem.SignInRefused);
    }

    private static async Task SettleAsync(params Computer[] computers)
    {
        for (var turn = 0; turn < 4; turn++)
        {
            foreach (var computer in computers)
            {
                (await computer.RoundAsync()).Problems.Should().BeEmpty();
            }
        }
    }

    /// <summary>Counts the files a computer downloads.</summary>
    private sealed class DownloadCounter
    {
        public int Count { get; private set; }

        public HttpMessageHandler Over(HttpMessageHandler server) => new Handler(this) { InnerHandler = server };

        private sealed class Handler(DownloadCounter counter) : DelegatingHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                counter.Count += request.Method == HttpMethod.Get && request.RequestUri?.AbsolutePath.StartsWith("/dav/", StringComparison.Ordinal) == true ? 1 : 0;
                return base.SendAsync(request, cancellationToken);
            }
        }
    }

    private sealed class Computer : IDisposable
    {
        private readonly DirectoryInfo _place = Directory.CreateTempSubdirectory("tidhold-sync-");
        private readonly SyncDatabase _database;
        private readonly HttpSyncServer _server;
        private readonly SyncRound _round;

        private Computer(HttpMessageHandler handler, string userName, string password, string name, SyncSettings settings)
        {
            Folder = Path.Combine(_place.FullName, "files");
            Directory.CreateDirectory(Folder);
            _database = new SyncDatabase(Path.Combine(_place.FullName, "state", "sync.db"));
            var names = LocalNames.Of(settings);
            var folder = new SyncFolder(Folder, names, TimeProvider.System);
            _database.StartOver(folder.CreateIdentity(), "home");
            var meter = new SyncMeter(settings, TimeProvider.System);
            _server = new HttpSyncServer(handler, new Uri("https://localhost/"), userName, password, settings, _database, meter);
            var executor = new SyncExecutor(folder, _server, _database, settings, name, TimeProvider.System);
            _round = new SyncRound(folder, names, _server, _database, executor, meter, settings, TimeProvider.System, NullLogger<SyncRound>.Instance);
        }

        public string Folder { get; }

        public static async Task<Computer> ConnectAsync(TidholdServerFactory factory, ShareTestSession user, string name, SyncSettings? settings = null, string? password = null, DownloadCounter? downloads = null) =>
            new(downloads?.Over(factory.Server.CreateHandler()) ?? factory.Server.CreateHandler(), "ana", password ?? (await CreateAppPasswordAsync(user, name)).Password, name, settings ?? new SyncSettings { SettleTime = TimeSpan.Zero });

        public Task<SyncResult> RoundAsync(bool mayDeleteMany = false) => _round.RunAsync(mayDeleteMany ? new DeletionAnswer(DeletionChoice.DeleteToo, int.MaxValue) : null, Token);

        public string PathOf(string path) => Path.Combine([Folder, .. path.Split('/')]);

        public void Write(string path, string content, DateTime? date = null)
        {
            var full = PathOf(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full) ?? Folder);
            File.WriteAllText(full, content);
            if (date is { } time)
            {
                File.SetLastWriteTimeUtc(full, time);
            }
        }

        public Dictionary<string, string> Read() => ReadBelow(Folder, own: false);

        public IEnumerable<string> ReadTrash() => ReadBelow(Folder, own: true).Values;

        public void Dispose()
        {
            _server.Dispose();
            _database.Dispose();
            _place.Delete(recursive: true);
        }

        private static Dictionary<string, string> ReadBelow(string folder, bool own) =>
            Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.None })
                .Select(file => (Path: Path.GetRelativePath(folder, file).Replace('\\', '/'), File: file))
                .Where(file => file.Path.StartsWith(SyncFolder.OwnFolderName, StringComparison.Ordinal) == own)
                .ToDictionary(file => file.Path, file => File.ReadAllText(file.File), StringComparer.Ordinal);
    }
}
