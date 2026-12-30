using System.Net;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using Tidhold.Server.Sync;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>What a synchronisation client reads: the full listing and the changes since its last visit (ADR 0059).</summary>
public sealed class SyncTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Tree_WhenTheHomeHasFolders_ListsEverythingBelowThenSaysItIsComplete()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Docs");
        await ana.CreateFolderAsync("Docs/Deep");
        (await ana.UploadAsync("Docs/Deep/a.txt")).Dispose();
        using var client = await DeviceAsync(factory, ana, "ana", "PC");

        var lines = await TreeAsync(client, string.Empty);

        lines[0].GetProperty("cursor").GetString().Should().NotBeNullOrEmpty();
        lines[1..^1].Select(line => line.GetProperty("path").GetString()).Should().BeEquivalentTo("Docs", "Docs/Deep", "Docs/Deep/a.txt");
        lines[^1].GetProperty("complete").GetInt32().Should().Be(3);
        using var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/dav/Docs/Deep/a.txt"), Token);
        lines.Single(line => Is(PathOf(line), "Docs/Deep/a.txt")).GetProperty("tag").GetString().Should().Be(head.Headers.ETag?.ToString());
    }

    public static TheoryData<string, string[]> Writes => new()
    {
        { "interface-upload", ["new.txt"] },
        { "interface-folder", ["New"] },
        { "interface-move", ["old.txt", "moved.txt"] },
        { "interface-delete", ["old.txt"] },
        { "dav-put", ["new.txt"] },
        { "dav-mkcol", ["New"] },
        { "dav-move", ["old.txt", "moved.txt"] },
        { "dav-copy", ["copied.txt"] },
        { "dav-delete", ["old.txt"] },
        { "trash-restore", ["old.txt"] },
        { "version-restore", ["old.txt"] },
    };

    [Theory]
    [MemberData(nameof(Writes))]
    public async Task Changes_WhenAnEntryIsWritten_NameEveryPathItTouched(string write, string[] expected)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        await PutAsync(client, "/dav/old.txt", "one");
        await PrepareAsync(write, ana, client);
        var cursor = await CursorAsync(client);

        await WriteAsync(write, ana, client);
        var answer = await ChangesAsync(client, cursor);

        answer.GetProperty("reset").GetBoolean().Should().BeFalse();
        var entries = answer.GetProperty("entries").EnumerateArray().ToList();
        entries.Select(PathOf).Should().BeEquivalentTo(expected);
        foreach (var entry in entries)
        {
            using var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/dav/" + PathOf(entry)), Token);
            (!Is(entry.GetProperty("kind").GetString(), "missing")).Should().Be(head.StatusCode != HttpStatusCode.NotFound);
        }

        var next = answer.GetProperty("cursor").GetString() ?? string.Empty;
        (await ChangesAsync(client, next)).GetProperty("entries").EnumerateArray().Should().BeEmpty();
    }

    [Fact]
    public async Task Changes_WhenSomeoneWritesInASharedFolder_ReachItsOwner()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var ben = await ShareTestSession.SignInAsync(factory, "ben");
        await ana.CreateFolderAsync("Team");
        var share = await ana.ShareAsync("Team");
        (await ana.GrantAsync(share, "user", ben.UserId, "write")).Dispose();
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var cursor = await CursorAsync(client);

        (await ben.UploadAsync("plan.txt", share)).Dispose();
        var answer = await ChangesAsync(client, cursor);

        answer.GetProperty("entries").EnumerateArray().Select(PathOf).Should().Equal("Team/plan.txt");
    }

    [Fact]
    public async Task Changes_WithAFolderPassword_ShowOnlyThatFolderFromItsRoot()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        using var client = await FolderDeviceAsync(factory, ana, "ana", "Vault");
        var cursor = await CursorAsync(client);

        (await ana.UploadAsync("secret.txt")).Dispose();
        (await ana.UploadAsync("Vault/db.kdbx")).Dispose();
        var answer = await ChangesAsync(client, cursor);
        var tree = await TreeAsync(client, string.Empty);

        answer.GetProperty("entries").EnumerateArray().Select(PathOf).Should().Equal("db.kdbx");
        tree[1..^1].Select(PathOf).Should().Equal("db.kdbx");
    }

    [Theory]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("999999-0011223344556677")]
    [InlineData("1-0011223344556677")]
    [InlineData("-1-0011223344556677")]
    public async Task Changes_WhenTheCursorIsUnknown_AskForAFullListing(string cursor)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        await PutAsync(client, "/dav/a.txt", "one");

        var answer = await ChangesAsync(client, cursor);

        answer.GetProperty("reset").GetBoolean().Should().BeTrue();
        answer.GetProperty("entries").EnumerateArray().Should().BeEmpty();
    }

    [Fact]
    public async Task Changes_WhenThereAreMoreThanOneAnswerHolds_ComeInSeveralAnswers()
    {
        using var factory = new TidholdServerFactory(settings: new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Sync:MaximumChangesPerAnswer"] = "2" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var cursor = await CursorAsync(client);
        foreach (var name in (string[])["a", "b", "c", "d", "e"])
        {
            await PutAsync(client, "/dav/" + name, name);
        }

        var seen = new List<string>();
        var more = true;
        while (more)
        {
            var answer = await ChangesAsync(client, cursor);
            seen.AddRange(answer.GetProperty("entries").EnumerateArray().Select(PathOf));
            cursor = answer.GetProperty("cursor").GetString() ?? string.Empty;
            more = answer.GetProperty("more").GetBoolean();
        }

        seen.Distinct(StringComparer.Ordinal).Should().BeEquivalentTo("a", "b", "c", "d", "e");
    }

    [Fact]
    public async Task Upload_WhenTheClientGivesTheOriginalDate_GivesItBackWithoutChangingTheTagRule()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var date = new DateTimeOffset(2019, 5, 4, 3, 2, 1, TimeSpan.Zero);

        await PutAsync(client, "/dav/a.txt", "one", date);
        using var first = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/dav/a.txt"), Token);
        await PutAsync(client, "/dav/a.txt", "two", date);
        using var second = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/dav/a.txt"), Token);
        using var moved = await client.SendAsync(Transfer("MOVE", "/dav/a.txt", "/dav/b.txt", overwrite: null), Token);
        var listed = (await TreeAsync(client, string.Empty)).Single(line => Is(PathOf(line), "b.txt"));

        // Two contents of the same length and date must never carry the same tag, or one would silently replace the other.
        second.Headers.ETag.Should().NotBe(first.Headers.ETag);
        moved.StatusCode.Should().Be(HttpStatusCode.Created);
        listed.GetProperty("modifiedAt").GetDateTimeOffset().Should().Be(date);
    }

    // The dates of a whole home would fill the memory of a small server.
    [Fact]
    public async Task Tree_WhenManyFilesHaveAnOriginalDate_ReadsFewDatesAtOnceAndGivesThemAll()
    {
        var rows = new RowCountInterceptor("FileOrigins");
        using var factory = new TidholdServerFactory(
            settings: new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Sync:EntriesReadAtOnce"] = "3" },
            configureServices: services => services.AddSingleton<IInterceptor>(rows));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Docs");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var date = new DateTimeOffset(2019, 5, 4, 3, 2, 1, TimeSpan.Zero);
        var paths = Enumerable.Range(0, 5).SelectMany(number => new[] { $"{number}.txt", $"Docs/{number}_%.txt" }).ToList();
        foreach (var (path, number) in paths.Select((path, number) => (path, number)))
        {
            await PutAsync(client, "/dav/" + Uri.EscapeDataString(path).Replace("%2F", "/", StringComparison.Ordinal), "one", date.AddDays(number));
        }

        var files = (await TreeAsync(client, string.Empty)).Where(line => line.TryGetProperty("tag", out _)).ToList();

        rows.Most.Should().BeInRange(1, 3);
        files.Where(line => line.GetProperty("modifiedAt").ValueKind == JsonValueKind.String).ToDictionary(PathOf, line => line.GetProperty("modifiedAt").GetDateTimeOffset(), StringComparer.Ordinal)
            .Should().BeEquivalentTo(paths.Select((path, number) => (path, number)).ToDictionary(pair => pair.path, pair => date.AddDays(pair.number), StringComparer.Ordinal));
    }

    [Fact]
    public async Task Upload_WhenAnotherClientReplacesTheFileWithoutADate_ForgetsTheOriginalDate()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var date = new DateTimeOffset(2019, 5, 4, 3, 2, 1, TimeSpan.Zero);
        await PutAsync(client, "/dav/a.txt", "one", date);

        await PutAsync(client, "/dav/a.txt", "two");
        var listed = (await TreeAsync(client, string.Empty)).Single(line => Is(PathOf(line), "a.txt"));

        listed.GetProperty("modifiedAt").GetDateTimeOffset().Should().BeAfter(date.AddYears(1));
    }

    [Fact]
    public async Task Upload_WhenTheOriginalDateCannotBeRead_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        using var request = new HttpRequestMessage(HttpMethod.Put, "/dav/a.txt") { Content = new StringContent("one") };
        request.Headers.TryAddWithoutValidation("Tidhold-Modified-At", "yesterday");

        using var response = await client.SendAsync(request, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await TreeAsync(client, string.Empty)).Should().HaveCount(2, "nothing was written");
    }

    [Fact]
    public async Task Tree_WithoutAnAppPassword_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var stranger = Client(factory, "ana", "wrong");

        using var refused = await stranger.GetAsync("/dav-sync/tree", Token);
        using var withCookie = await ana.Api.Client.GetAsync("/dav-sync/tree", Token);

        refused.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        withCookie.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Changes_WithTheCursorOfAnotherAccount_RevealNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var hers = await DeviceAsync(factory, ana, "ana", "PC");
        using var his = await DeviceAsync(factory, bob, "bob", "PC");
        var cursor = await CursorAsync(hers);
        await PutAsync(hers, "/dav/private.txt", "one");

        var answer = await ChangesAsync(his, cursor);
        var tree = await TreeAsync(his, string.Empty);

        answer.GetProperty("reset").GetBoolean().Should().BeTrue();
        answer.GetProperty("entries").EnumerateArray().Should().BeEmpty();
        tree.Should().HaveCount(2, "only the cursor and the last line");
    }

    [Fact]
    public async Task Tree_WithAPasswordForCalendars_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var calendars = await PimTestClients.CalendarDeviceAsync(factory, ana, "ana");

        using var response = await calendars.GetAsync("/dav-sync/tree", Token);

        response.StatusCode.Should().BeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("../")]
    [InlineData("..%2F..")]
    [InlineData("missing")]
    public async Task Tree_WhenThePathIsNotAFolderOfTheHome_IsRefused(string path)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");

        using var response = await client.GetAsync("/dav-sync/tree?path=" + path, Token);

        response.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(true, 3)]
    [InlineData(false, 2)]
    public async Task WriteTree_WhenTheDiskWentAwayMeanwhile_DoesNotSayItIsComplete(bool isStillThere, int lines)
    {
        var folder = Directory.CreateTempSubdirectory("tidhold-tree-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(folder.FullName, "a.txt"), "one", Token);
            var grant = new FileAccessGrant(Guid.Empty, Guid.Empty, string.Empty, SpaceAccess.Owner, Guid.Empty, folder.FullName, folder.FullName, folder.FullName);
            var tree = new SyncTree(
                folder,
                RelativePath.Root,
                grant,
                _ => Task.FromResult<IReadOnlyDictionary<(string Path, string Tag), DateTimeOffset>>(new Dictionary<(string Path, string Tag), DateTimeOffset>()),
                new FileNameRules(PortableNames: false, MaximumPathLength: 4096, OperatingSystem.IsWindows()),
                EntriesReadAtOnce: 1000);
            using var output = new MemoryStream();

            await SyncTreeWriter.WriteAsync(output, tree, new SyncCursor(1, 1), () => Task.FromResult(isStillThere), Token);

            Encoding.UTF8.GetString(output.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries).Should().HaveCount(lines);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task EveryRoute_WhenTheDiskIsNotMounted_AnswersUnavailableAndCreatesNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        await PutAsync(client, "/dav/a.txt", "one");
        var cursor = await CursorAsync(client);

        // What Linux shows once the disk is gone: the folder it was mounted on, empty.
        var root = Path.Combine(factory.DataDirectory, "files");
        Directory.Move(root, root + "-away");
        Directory.CreateDirectory(root);
        using var tree = await client.GetAsync("/dav-sync/tree", Token);
        using var changes = await client.GetAsync("/dav-sync/changes?since=" + cursor, Token);
        using var entry = await client.GetAsync("/dav-sync/entry?path=a.txt", Token);
        using var upload = await client.PutAsync("/dav/b.txt", new StringContent("two"), Token);
        var created = Directory.EnumerateFileSystemEntries(root).ToList();
        Directory.Delete(root);
        Directory.Move(root + "-away", root);
        var back = await TreeAsync(client, string.Empty);

        new[] { tree.StatusCode, changes.StatusCode, entry.StatusCode, upload.StatusCode }.Should().AllBeEquivalentTo(HttpStatusCode.ServiceUnavailable);
        created.Should().BeEmpty("nothing may be written in place of an absent disk");
        back[1..^1].Select(PathOf).Should().Equal("a.txt");
    }

    [Fact]
    public async Task MarkKnownDisks_WhenALocationComesFromAnOlderVersion_MarksItOnlyOnceItHoldsFiles()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.ListAsync(string.Empty)).Dispose();
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        var marker = scope.ServiceProvider.GetRequiredService<StorageLocationMarker>();
        var location = await database.StorageLocations.SingleAsync(Token);
        File.Delete(StorageLocationMarker.PathOf(location));
        location.Marker = StorageMarker.None;
        await database.SaveChangesAsync(Token);

        await marker.MarkKnownDisksAsync(atStart: true, Token);
        var whileEmpty = location.Marker;
        (await ana.UploadAsync("a.txt")).Dispose();
        await marker.MarkKnownDisksAsync(atStart: true, Token);

        whileEmpty.Should().Be(StorageMarker.None, "an empty folder may be the one an absent disk is mounted on");
        location.Marker.Should().Be(StorageMarker.Written);
        File.Exists(StorageLocationMarker.PathOf(location)).Should().BeTrue();
    }

    [Fact]
    public async Task MarkKnownDisks_WhenTheDiskIsAbsentAtTheFirstStart_WaitsForItInsteadOfMarkingTheEmptyFolder()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("a.txt")).Dispose();
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        var marker = scope.ServiceProvider.GetRequiredService<StorageLocationMarker>();
        var location = await database.StorageLocations.SingleAsync(Token);
        File.Delete(StorageLocationMarker.PathOf(location));
        location.Marker = StorageMarker.None;
        await database.SaveChangesAsync(Token);
        Directory.Move(location.RootPath, location.RootPath + "-away");
        Directory.CreateDirectory(location.RootPath);

        await marker.MarkKnownDisksAsync(atStart: true, Token);
        using var refused = await ana.UploadAsync("b.txt");
        await marker.MarkKnownDisksAsync(atStart: false, Token);
        var whileAbsent = location.Marker;
        var created = Directory.EnumerateFileSystemEntries(location.RootPath).ToList();
        Directory.Delete(location.RootPath);
        Directory.Move(location.RootPath + "-away", location.RootPath);
        await marker.MarkKnownDisksAsync(atStart: false, Token);

        refused.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        whileAbsent.Should().Be(StorageMarker.Awaited);
        created.Should().BeEmpty();
        location.Marker.Should().Be(StorageMarker.Written);
        (await ana.NamesAsync(string.Empty)).Should().Equal("a.txt");
    }

    [Theory]
    [InlineData("/dav-sync/space")]
    [InlineData("/dav-sync/tree")]
    [InlineData("/dav-sync/entry?path=")]
    public async Task EveryRoute_WhenAShareIsNamed_OpensTheOwnFilesOnly(string address)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");

        using var response = await client.GetAsync(address + (address.Contains('?', StringComparison.Ordinal) ? "&" : "?") + "share=not-an-id", Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK, "a share in the address is not even read");
    }

    [Fact]
    public async Task TreeAndEntry_WhenANameCannotBeOpened_SayUnavailableRatherThanNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        await PutAsync(client, "/dav/a.txt", "one");
        var home = Path.GetDirectoryName(Directory.EnumerateFiles(factory.DataDirectory, "a.txt", SearchOption.AllDirectories).Single()) ?? string.Empty;

        // A name in decomposed form, as a copy made outside Tidhold can leave.
        const string name = "e\u0301te\u0301.txt";
        await File.WriteAllTextAsync(Path.Combine(home, name), "two", Token);
        var listed = await TreeAsync(client, string.Empty);

        listed[^1].GetProperty("complete").GetInt32().Should().Be(2);
        listed.Single(line => Is(PathOf(line), name)).GetProperty("kind").GetString().Should().Be("unavailable");
    }

    [Fact]
    public async Task Entry_WhenAReplaceIsUnderWay_WaitsForItInsteadOfSayingMissing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        await PutAsync(client, "/dav/a.txt", "one");
        var file = Directory.EnumerateFiles(factory.DataDirectory, "a.txt", SearchOption.AllDirectories).Single();
        var held = await factory.Services.GetRequiredService<FileReplaceGate>().EnterAsync(ana.UserId, "a.txt", Token);
        File.Move(file, file + ".aside");

        var asked = client.GetAsync("/dav-sync/entry?path=a.txt", Token);
        await Task.Delay(TimeSpan.FromMilliseconds(500), Token);
        var answeredTooSoon = asked.IsCompleted;
        File.Move(file + ".aside", file);
        held.Dispose();
        using var response = await asked;

        answeredTooSoon.Should().BeFalse();
        (await response.ReadJsonAsync(Token)).GetProperty("kind").GetString().Should().Be("file");
    }

    [Fact]
    public async Task Entry_WhenAFileWasDeleted_SaysMissing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");

        using var response = await client.GetAsync("/dav-sync/entry?path=never/was.txt", Token);

        (await response.ReadJsonAsync(Token)).GetProperty("kind").GetString().Should().Be("missing");
    }

    [Fact]
    public async Task Changes_WhenOnlyTheCaseOfANameChanges_KeepOneOfTheTwo()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        await PutAsync(client, "/dav/a.txt", "one");
        var cursor = await CursorAsync(client);

        (await ana.MoveAsync("a.txt", "A.txt")).Dispose();
        var entries = (await ChangesAsync(client, cursor)).GetProperty("entries").EnumerateArray().ToList();

        entries.Single(entry => Is(PathOf(entry), "a.txt")).GetProperty("kind").GetString().Should().Be("missing");
        entries.Single(entry => Is(PathOf(entry), "A.txt")).GetProperty("kind").GetString().Should().Be("file");
    }

    [Fact]
    public async Task Changes_WhenAFolderAboveTheOneOfThePasswordIsRenamed_AskToReadTheWholeFolder()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("P");
        await ana.CreateFolderAsync("P/X");
        using var client = await FolderDeviceAsync(factory, ana, "ana", "P/X");
        var cursor = await CursorAsync(client);

        (await ana.UploadAsync("P/X/a.txt")).Dispose();
        (await ana.MoveAsync("P", "Q")).Dispose();
        var answer = await ChangesAsync(client, cursor);

        answer.GetProperty("entries").EnumerateArray().Select(PathOf).Should().Contain(string.Empty, "the change made before the rename must not be lost");
    }

    [Theory]
    [InlineData("a/b", "", "a/b")]
    [InlineData("Vault", "Vault", "")]
    [InlineData("Vault/x", "Vault", "x")]
    [InlineData("", "Vault", "")]
    [InlineData("P", "P/X", "")]
    [InlineData("Vaults/x", "Vault", null)]
    [InlineData("other", "Vault", null)]
    public void BelowSpace_WhenAPathIsSeenFromAFolder_KeepsOnlyWhatConcernsIt(string homePath, string spaceFolder, string? expected) =>
        SyncPaths.BelowSpace(homePath, spaceFolder).Should().Be(expected);

    [Fact]
    public async Task PurgeExpired_WhenAnAccountHasTooManyLines_KeepsTheLastOnes()
    {
        using var factory = new TidholdServerFactory(settings: new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Sync:MaximumJournalLines"] = "100" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var scope = factory.Services.CreateScope();
        var journal = scope.ServiceProvider.GetRequiredService<FileChangeJournal>();
        await journal.RecordAsync(ana.UserId, [.. Enumerable.Range(0, 250).Select(number => $"file {number}")]);

        await journal.PurgeExpiredAsync(Token);

        var kept = await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().FileChanges.AsNoTracking().OrderBy(change => change.Id).Select(change => change.Path).ToListAsync(Token);
        kept.Should().HaveCount(100).And.HaveElementAt(0, "file 150").And.HaveElementAt(99, "file 249");
    }

    [Fact]
    public async Task PurgeExpired_WhenLinesAreOld_KeepsTheLastOneSoThatCursorsStayValid()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var old = await CursorAsync(client);
        await PutAsync(client, "/dav/a.txt", "one");
        await PutAsync(client, "/dav/b.txt", "one");
        var last = await CursorAsync(client);

        using (var scope = factory.Services.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
            var longAgo = DateTimeOffset.UtcNow.AddYears(-1);
            await database.FileChanges.ExecuteUpdateAsync(update => update.SetProperty(change => change.At, longAgo), Token);
            await scope.ServiceProvider.GetRequiredService<FileChangeJournal>().PurgeExpiredAsync(Token);
        }

        (await ChangesAsync(client, old)).GetProperty("reset").GetBoolean().Should().BeTrue();
        (await ChangesAsync(client, last)).GetProperty("reset").GetBoolean().Should().BeFalse();
    }

    private static async Task PrepareAsync(string write, ShareTestSession ana, HttpClient client)
    {
        if (Is(write, "trash-restore"))
        {
            (await ana.DeleteAsync("old.txt")).Dispose();
        }
        else if (Is(write, "version-restore"))
        {
            await PutAsync(client, "/dav/old.txt", "two");
        }
    }

    private static async Task WriteAsync(string write, ShareTestSession ana, HttpClient client)
    {
        using var response = write switch
        {
            "interface-upload" => await ana.UploadAsync("new.txt"),
            "interface-folder" => await ana.Api.PostAsync("/api/files/folders", new { path = "New" }, Token),
            "interface-move" => await ana.MoveAsync("old.txt", "moved.txt"),
            "interface-delete" => await ana.DeleteAsync("old.txt"),
            "dav-put" => await client.PutAsync("/dav/new.txt", new StringContent("new"), Token),
            "dav-mkcol" => await client.SendAsync(new HttpRequestMessage(new HttpMethod("MKCOL"), "/dav/New"), Token),
            "dav-move" => await client.SendAsync(Transfer("MOVE", "/dav/old.txt", "/dav/moved.txt", overwrite: null), Token),
            "dav-copy" => await client.SendAsync(Transfer("COPY", "/dav/old.txt", "/dav/copied.txt", overwrite: null), Token),
            "dav-delete" => await client.DeleteAsync("/dav/old.txt", Token),
            "trash-restore" => await ana.Api.PostAsync($"/api/trash/{await FirstIdAsync(ana, "/api/trash", "items")}/restore", new { }, Token),
            "version-restore" => await ana.Api.PostAsync(
                $"/api/files/versions/{await FirstIdAsync(ana, "/api/files/versions?path=old.txt", "versions")}/restore?path=old.txt", new { }, Token),
            _ => throw new ArgumentOutOfRangeException(nameof(write), write, "An unknown way to write."),
        };
        response.IsSuccessStatusCode.Should().BeTrue($"{write} answered {(int)response.StatusCode}");
    }

    private static async Task<Guid> FirstIdAsync(ShareTestSession session, string url, string list) =>
        (await session.GetJsonAsync(url)).GetProperty(list).EnumerateArray().First().GetProperty("id").GetGuid();

    private static async Task PutAsync(HttpClient client, string url, string text, DateTimeOffset? modifiedAt = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, url) { Content = new StringContent(text) };
        if (modifiedAt is { } date)
        {
            request.Headers.TryAddWithoutValidation("Tidhold-Modified-At", date.ToString("O"));
        }

        using var response = await client.SendAsync(request, Token);
        response.IsSuccessStatusCode.Should().BeTrue();
    }

    private static async Task<string> CursorAsync(HttpClient client) =>
        (await TreeAsync(client, string.Empty))[0].GetProperty("cursor").GetString() ?? string.Empty;

    private static async Task<JsonElement[]> TreeAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync("/dav-sync/tree?path=" + Uri.EscapeDataString(path), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var text = await response.Content.ReadAsStringAsync(Token);
        return [.. text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonSerializer.Deserialize<JsonElement>(line))];
    }

    private static async Task<JsonElement> ChangesAsync(HttpClient client, string cursor)
    {
        using var response = await client.GetAsync("/dav-sync/changes?since=" + Uri.EscapeDataString(cursor), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.ReadJsonAsync(Token);
    }

    private static bool Is(string? text, string expected) => string.Equals(text, expected, StringComparison.Ordinal);

    private static string PathOf(JsonElement entry) => entry.TryGetProperty("path", out var path) ? path.GetString() ?? string.Empty : string.Empty;
}
