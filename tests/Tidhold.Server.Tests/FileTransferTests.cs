using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Tidhold.Server.Files;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Tests;

public sealed class FileTransferTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_WhenTheHomeIsNew_ReturnsNoEntry()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");

        var listing = await ListAsync(ana, string.Empty);

        listing.GetProperty("path").GetString().Should().BeEmpty();
        listing.GetProperty("entries").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task List_WhenSignedOut_Answers401()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        using var response = await client.GetAsync(new Uri("/api/files/list", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CreateFolder_WhenTheParentExists_ListsTheFolderBeforeTheFiles()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        (await UploadAsync(ana, "a.txt", [1])).Dispose();

        using var response = await ana.PostAsync("/api/files/folders", new { path = "Photos" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var entries = (await ListAsync(ana, string.Empty)).GetProperty("entries").EnumerateArray().ToArray();
        entries.Select(entry => entry.GetProperty("name").GetString()).Should().Equal("Photos", "a.txt");
        entries[0].GetProperty("isFolder").GetBoolean().Should().BeTrue();
        entries[1].GetProperty("size").GetInt64().Should().Be(1);
    }

    [Fact]
    public async Task CreateFolder_WhenTheFolderExists_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        (await ana.PostAsync("/api/files/folders", new { path = "Photos" }, Token)).Dispose();

        using var response = await ana.PostAsync("/api/files/folders", new { path = "Photos" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CreateFolder_WhenTheParentIsMissing_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");

        using var response = await ana.PostAsync("/api/files/folders", new { path = "Missing/Photos" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Upload_ThenDownload_ReturnsTheSameBytesAsAnAttachment()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        var content = new byte[3 * 1024 * 1024];
        new Random(7).NextBytes(content);

        using var upload = await UploadAsync(ana, "Report final.pdf", content);
        using var download = await ana.Client.GetAsync(ContentUri("Report final.pdf"), Token);

        upload.StatusCode.Should().Be(HttpStatusCode.Created);
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        (await download.Content.ReadAsByteArrayAsync(Token)).Should().Equal(content);
        (download.Content.Headers.ContentType?.MediaType).Should().Be("application/octet-stream");
        (download.Content.Headers.ContentDisposition?.DispositionType).Should().Be("attachment");
        (download.Content.Headers.ContentDisposition?.FileNameStar).Should().Be("Report final.pdf");
    }

    [Fact]
    public async Task Download_WhenARangeIsAsked_ReturnsThatPart()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        (await UploadAsync(ana, "a.bin", [0, 1, 2, 3, 4, 5, 6, 7, 8, 9])).Dispose();
        using var request = new HttpRequestMessage(HttpMethod.Get, ContentUri("a.bin"));
        request.Headers.Range = new RangeHeaderValue(2, 4);

        using var response = await ana.Client.SendAsync(request, Token);

        response.StatusCode.Should().Be(HttpStatusCode.PartialContent);
        (await response.Content.ReadAsByteArrayAsync(Token)).Should().Equal(2, 3, 4);
    }

    [Fact]
    public async Task Download_WhenTheFileIsMissing_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");

        using var response = await ana.Client.GetAsync(ContentUri("missing.txt"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Download_WhenThePathIsAFolder_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        (await ana.PostAsync("/api/files/folders", new { path = "Photos" }, Token)).Dispose();

        using var response = await ana.Client.GetAsync(ContentUri("Photos"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Upload_WhenTheFileExists_Answers409UnlessOverwriteIsAsked()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        (await UploadAsync(ana, "a.txt", [1])).Dispose();

        using var refused = await UploadAsync(ana, "a.txt", [2]);
        using var replaced = await UploadAsync(ana, "a.txt", [3], overwrite: true);
        using var download = await ana.Client.GetAsync(ContentUri("a.txt"), Token);

        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        replaced.StatusCode.Should().Be(HttpStatusCode.Created);
        (await download.Content.ReadAsByteArrayAsync(Token)).Should().Equal(3);
    }

    [Fact]
    public async Task Upload_WhenTheFileToReplaceIsOpenElsewhere_NeverAnswersAServerError()
    {
        var logs = new CollectingLoggerProvider();
        using var factory = new TidholdServerFactory(configureServices: services => services.AddSingleton<ILoggerProvider>(logs));
        using var ana = await SignInAsync(factory, "ana");
        (await UploadAsync(ana, "a.txt", [1])).Dispose();
        var file = Directory.EnumerateFiles(Path.Combine(factory.DataDirectory, "files"), "a.txt", SearchOption.AllDirectories).Single();

        // A download or a thumbnail reading the file: Windows refuses to replace a file opened without delete sharing.
        HttpResponseMessage response;
        await using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            response = await UploadAsync(ana, "a.txt", [2], overwrite: true);
        }

        using (response)
        {
            response.StatusCode.Should().BeOneOf(HttpStatusCode.Created, HttpStatusCode.Conflict);
            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                logs.Entries.Should().Contain(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("could not replace", StringComparison.Ordinal), "a refusal that may hide a permission problem must reach the administrator");
            }
        }
    }

    [Fact]
    public async Task Upload_WhenTheTargetIsAFolder_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        (await ana.PostAsync("/api/files/folders", new { path = "Photos" }, Token)).Dispose();

        using var response = await UploadAsync(ana, "Photos", [1], overwrite: true);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Upload_WhenTheParentFolderIsMissing_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");

        using var response = await UploadAsync(ana, "Missing/a.txt", [1]);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Upload_WhenTheBodyIsLargerThanTheLimit_Answers413AndKeepsNothing(bool announcesLength)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Files:MaximumUploadBytes"] = "1024" });
        using var ana = await SignInAsync(factory, "ana");
        HttpContent body = announcesLength ? new ByteArrayContent(new byte[2048]) : new StreamContent(new UnknownLengthStream(new byte[2048]));

        using var response = await ana.SendContentAsync(HttpMethod.Put, ContentUri("big.bin").ToString(), body, Token);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        (await ListAsync(ana, string.Empty)).GetProperty("entries").GetArrayLength().Should().Be(0);
        var uploads = Path.Combine(factory.DataDirectory, "files", ".uploads");
        (Directory.Exists(uploads) ? Directory.EnumerateFiles(uploads) : []).Should().BeEmpty();
    }

    [Fact]
    public async Task Upload_WhenTheDiskWouldFallBelowTheMinimum_Answers507()
    {
        const long oneMegabyte = 1024 * 1024;
        using var factory = new TidholdServerFactory(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Storage:MinimumFreeSpaceMegabytes"] = "100" },
            services => services.Replace(ServiceDescriptor.Singleton<IFreeSpaceReader>(new FixedFreeSpaceReader(100 * oneMegabyte))));
        using var ana = await SignInAsync(factory, "ana");

        using var response = await UploadAsync(ana, "a.bin", new byte[1024]);

        response.StatusCode.Should().Be(HttpStatusCode.InsufficientStorage);
    }

    [Fact]
    public async Task Upload_WhenTheDiskFillsDuringAnUploadWithoutLength_Answers507AndKeepsNothing()
    {
        var reader = new DroppingFreeSpaceReader(readsWithSpace: 1);
        using var factory = new TidholdServerFactory(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Files:FreeSpaceCheckBytes"] = "4096" },
            services => services.Replace(ServiceDescriptor.Singleton<IFreeSpaceReader>(reader)));
        using var ana = await SignInAsync(factory, "ana");

        using var response = await ana.SendContentAsync(HttpMethod.Put, ContentUri("a.bin").ToString(), new StreamContent(new UnknownLengthStream(new byte[64 * 1024])), Token);

        response.StatusCode.Should().Be(HttpStatusCode.InsufficientStorage);
        reader.Reads.Should().BeGreaterThan(1, "the space must be checked again while the body arrives");
        (await ListAsync(ana, string.Empty)).GetProperty("entries").GetArrayLength().Should().Be(0);
        Directory.EnumerateFiles(Path.Combine(factory.DataDirectory, "files", ".uploads")).Should().BeEmpty();
    }

    [Fact]
    public async Task Upload_WhenTheUserRunsTooManyUploadsAtOnce_Answers429()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Files:MaximumConcurrentUploadsPerUser"] = "1" });
        using var ana = await SignInAsync(factory, "ana");
        var anaId = (await factory.FindUserAsync("ana")).Id;
        var slots = factory.Services.GetRequiredService<UploadSlots>();

        HttpStatusCode whileRunning;
        using (slots.TryTake(anaId, maximum: 1))
        {
            using var refused = await UploadAsync(ana, "second.bin", [1]);
            whileRunning = refused.StatusCode;
        }

        using var accepted = await UploadAsync(ana, "second.bin", [1]);

        whileRunning.Should().Be(HttpStatusCode.TooManyRequests);
        accepted.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public void TryTake_WhenTheUserHoldsEverySlot_RefusesUntilOneIsGivenBack()
    {
        var slots = new UploadSlots();
        var userId = Guid.NewGuid();

        var first = slots.TryTake(userId, maximum: 1);
        var second = slots.TryTake(userId, maximum: 1);
        var otherUser = slots.TryTake(Guid.NewGuid(), maximum: 1);
        first?.Dispose();
        var third = slots.TryTake(userId, maximum: 1);

        first.Should().NotBeNull();
        second.Should().BeNull();
        otherUser.Should().NotBeNull();
        third.Should().NotBeNull();
    }

    [Fact]
    public async Task Upload_WhenTheAntiforgeryTokenIsMissing_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        using var request = new HttpRequestMessage(HttpMethod.Put, ContentUri("a.txt")) { Content = new ByteArrayContent([1]) };

        using var response = await ana.Client.SendAsync(request, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("/api/files/list?path=..")]
    [InlineData("/api/files/content?path=..%2F..%2Fsecret")]
    [InlineData("/api/files/content?path=a%5C..%5Cb")]
    public async Task Files_WhenThePathTriesToLeaveTheHome_Answers400(string route)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");

        using var response = await ana.Client.GetAsync(new Uri(route, UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Files_WhenAnotherUserAsks_DoesNotShowTheFirstUsersFiles()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        using var bob = await SignInAsync(factory, "bob");
        (await UploadAsync(ana, "private.txt", [1])).Dispose();

        var bobListing = await ListAsync(bob, string.Empty);
        using var bobDownload = await bob.Client.GetAsync(ContentUri("private.txt"), Token);

        bobListing.GetProperty("entries").GetArrayLength().Should().Be(0);
        bobDownload.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Files_WhenTheLocationIsUnavailable_Answers503()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        await ListAsync(ana, string.Empty);
        Directory.Delete(Path.Combine(factory.DataDirectory, "files"), recursive: true);

        using var response = await ana.Client.GetAsync(new Uri("/api/files/list", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task RemoveLeftovers_WhenAnUploadWasInterrupted_DeletesItsPartialFile()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        await ListAsync(ana, string.Empty);
        var uploads = Directory.CreateDirectory(Path.Combine(factory.DataDirectory, "files", ".uploads")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(uploads, "interrupted.part"), [1], Token);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<UploadLeftoverCleaner>().RemoveLeftoversAsync(Token);
        }

        Directory.EnumerateFiles(uploads).Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveLeftovers_WhenAPartialFileCannotBeDeleted_DeletesTheOthersAndGoesOn()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to delete an open file.");
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        await ListAsync(ana, string.Empty);
        var uploads = Directory.CreateDirectory(Path.Combine(factory.DataDirectory, "files", ".uploads")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(uploads, "b.part"), [1], Token);
        await using var open = new FileStream(Path.Combine(uploads, "a.part"), FileMode.Create, FileAccess.Write, FileShare.None);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<UploadLeftoverCleaner>().RemoveLeftoversAsync(Token);
        }

        Directory.EnumerateFiles(uploads).Select(Path.GetFileName).Should().Equal("a.part");
    }

    [Fact]
    public async Task RemoveLeftovers_WhenAFolderCopyWasInterrupted_DeletesItsPartialFolders()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        await ListAsync(ana, string.Empty);
        var uploads = Directory.CreateDirectory(Path.Combine(factory.DataDirectory, "files", ".uploads")).FullName;
        Directory.CreateDirectory(Path.Combine(uploads, "copy.part", "Photos"));
        Directory.CreateDirectory(Path.Combine(uploads, "copy.part.parts"));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<UploadLeftoverCleaner>().RemoveLeftoversAsync(Token);
        }

        Directory.EnumerateFileSystemEntries(uploads).Should().BeEmpty();
    }

    private static Uri ContentUri(string path, bool overwrite = false) =>
        new($"/api/files/content?path={Uri.EscapeDataString(path)}{(overwrite ? "&overwrite=true" : string.Empty)}", UriKind.Relative);

    private static async Task<ApiSession> SignInAsync(TidholdServerFactory factory, string userName)
    {
        await factory.CreateUserAsync(userName);
        var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(userName, AccountSeeder.Password, Token)).Dispose();
        return session;
    }

    private static async Task<JsonElement> ListAsync(ApiSession session, string path)
    {
        using var response = await session.Client.GetAsync(new Uri($"/api/files/list?path={Uri.EscapeDataString(path)}", UriKind.Relative), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.ReadJsonAsync(Token);
    }

    private static Task<HttpResponseMessage> UploadAsync(ApiSession session, string path, byte[] content, bool overwrite = false) =>
        session.SendContentAsync(HttpMethod.Put, ContentUri(path, overwrite).ToString(), new ByteArrayContent(content), Token);

    /// <summary>Reports plenty of space for the first reads, then a full disk.</summary>
    private sealed class DroppingFreeSpaceReader(int readsWithSpace) : IFreeSpaceReader
    {
        private int _reads;

        public int Reads => Volatile.Read(ref _reads);

        public long? GetAvailableBytes(string directory) => Interlocked.Increment(ref _reads) <= readsWithSpace ? long.MaxValue / 2 : 0;
    }

    private sealed class FixedFreeSpaceReader(long availableBytes) : IFreeSpaceReader
    {
        public long? GetAvailableBytes(string directory) => availableBytes;
    }

    /// <summary>A body sent without Content-Length, as a chunked upload is.</summary>
    private sealed class UnknownLengthStream(byte[] content) : MemoryStream(content)
    {
        public override bool CanSeek => false;
    }
}
