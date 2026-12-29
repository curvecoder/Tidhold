using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Tests;

/// <summary>What the client makes of answers that do not come from Tidhold, or that are cut on the way.</summary>
public sealed class HttpSyncServerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(HttpStatusCode.OK, "text/html", "<html>Sign in to the Wi-Fi</html>")]
    [InlineData(HttpStatusCode.OK, "application/json", "{}")]
    [InlineData(HttpStatusCode.OK, "application/json", "[]")]
    [InlineData(HttpStatusCode.OK, "application/json", "")]
    [InlineData(HttpStatusCode.BadRequest, "text/plain", "no")]
    [InlineData(HttpStatusCode.Forbidden, "text/html", "blocked")]
    [InlineData(HttpStatusCode.InternalServerError, "text/html", "error")]
    [InlineData(HttpStatusCode.Redirect, "text/html", "elsewhere")]
    [InlineData(HttpStatusCode.NotFound, "text/html", "no such page")]
    public async Task RunOnce_WhenTheAnswerIsNotFromTidhold_KeepsEveryFileAndTriesAgainLater(HttpStatusCode status, string type, string body)
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "one");
        await fixture.RunAsync();
        await fixture.RunAsync();
        using var handler = new AnsweringHandler(_ => Answer(status, type, body));
        using var server = Server(handler, fixture);
        var last = new SyncStatus(SyncState.Starting, []);
        var runner = Runner(fixture, server, reported => last = reported);

        var (wait, _) = await runner.RunOnceAsync(Token);

        last.State.Should().Be(SyncState.Offline);
        wait.Should().BeGreaterThan(TimeSpan.Zero);
        fixture.Read().Should().ContainKey("a.txt");
    }

    [Fact]
    public async Task Download_WhenTheBodyIsCutOrReplaced_GivesNothing()
    {
        using var fixture = new EngineFixture();
        using var handler = new AnsweringHandler(request => (request.RequestUri?.AbsolutePath.StartsWith("/dav/", StringComparison.Ordinal) ?? false)
            ? Answer(HttpStatusCode.OK, "application/octet-stream", "cut")
            : Answer(HttpStatusCode.OK, "application/json", """{"path":"a.txt","kind":"file","tag":"\"1\"","size":10}"""));
        using var server = Server(handler, fixture);

        var entry = await server.DownloadAsync("a.txt", "\"1\"", fixture.Folder.NewIncomingFile(), Token);

        entry.Should().BeNull();
    }

    // Tidhold and the proxy before it each have a limit, and answer the same.
    [Theory]
    [InlineData("application/problem+json", """{"title":"The file is too large."}""")]
    [InlineData("text/html", "<h1>413</h1>")]
    public async Task Round_WhenAFileIsLargerThanTheServerAllows_SaysThatItIsItsSize(string type, string body)
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.zip", "one");
        using var handler = new AnsweringHandler(_ => Answer(HttpStatusCode.RequestEntityTooLarge, type, body));
        using var server = Server(handler, fixture);
        fixture.Server.Uploading = () => server.UploadAsync("a.zip", new FileInfo(fixture.PathOf("a.zip")), string.Empty, Token);

        var result = await fixture.RunAsync();

        result.Problems.Should().ContainSingle().Which.Kind.Should().Be(SyncProblemKind.TooLarge);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Upload_WhenAShareRefusesTheName_StopsOnlyIfTheShareIsGone(bool isGone)
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "one");
        using var handler = new AnsweringHandler(request => !isGone && (request.RequestUri?.AbsolutePath.EndsWith("/space", StringComparison.Ordinal) ?? false)
            ? Answer(HttpStatusCode.OK, "application/json", """{"space":"x","right":"write","onlyFile":null}""")
            : Answer(HttpStatusCode.NotFound, "text/plain", "no"));
        using var server = Server(handler, fixture, share: Guid.NewGuid());

        var thrown = await Record.ExceptionAsync(async () => await server.UploadAsync("a.txt", new FileInfo(fixture.PathOf("a.txt")), string.Empty, Token));

        ServerProblem? problem = thrown is ServerUnavailableException unavailable ? unavailable.Problem : null;
        problem.Should().Be(isGone ? ServerProblem.ShareGone : null);
        thrown.Should().BeOfType(isGone ? typeof(ServerUnavailableException) : typeof(SyncException));
    }

    [Fact]
    public async Task ReadShares_WhenTheServerIsOlder_TellsThereAreNone()
    {
        using var fixture = new EngineFixture();
        using var handler = new AnsweringHandler(_ => Answer(HttpStatusCode.OK, "text/html", "<html>Tidhold</html>"));
        using var server = Server(handler, fixture);

        (await server.ReadSharesAsync(Token)).Should().BeEmpty();
    }

    [Fact]
    public async Task Upload_WhenOneFileMakesTheServerFail_LeavesTheOthersGoOn()
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "one");
        using var handler = new AnsweringHandler(_ => Answer(HttpStatusCode.InternalServerError, "text/plain", "error"));
        using var server = Server(handler, fixture);
        var upload = () => server.UploadAsync("a.txt", new FileInfo(fixture.PathOf("a.txt")), string.Empty, Token);

        // A SyncException is reported for the entry, and the round goes on with the next one.
        await upload.Should().ThrowAsync<SyncException>();
    }

    [Theory]
    [InlineData(1024)]
    [InlineData(1)]
    public async Task Upload_WhenTheServerLimitsRequests_WaitsAsAskedAndSendsTheWholeFile(int partsFrom)
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, PartsFromBytes = partsFrom });
        fixture.Write("a.txt", "one");
        var (sent, lastRefusal, id) = (new List<string>(), string.Empty, Guid.NewGuid());
        using var handler = new AnsweringHandler(request =>
        {
            // Each request is refused once, after its body was read.
            var name = $"{request.Method} {request.RequestUri?.PathAndQuery}";
            var body = request.Content is { } content ? new StreamReader(content.ReadAsStream(Token)).ReadToEnd() : string.Empty;
            if (!string.Equals(lastRefusal, name, StringComparison.Ordinal))
            {
                lastRefusal = name;
                return Refusal(TimeSpan.FromSeconds(1));
            }

            sent.Add(body);
            var isPart = name.Contains("offset", StringComparison.Ordinal);
            var isWhole = name.StartsWith("PUT /dav/", StringComparison.Ordinal);
            var received = isPart ? 3 : 0;
            var answer = Answer(HttpStatusCode.OK, "application/json", $$"""{"id":"{{id}}","received":{{received}},"size":3,"maximumPartBytes":100}""");
            if (isWhole || name.EndsWith("publish", StringComparison.Ordinal))
            {
                answer.Headers.ETag = new EntityTagHeaderValue("\"3-a\"");
            }

            return answer;
        });
        var meter = new ActingMeter();
        using var server = Server(handler, fixture, meter);

        // One byte at a time would need three parts: the server says it has the whole file after the first.
        var tag = await server.UploadAsync("a.txt", new FileInfo(fixture.PathOf("a.txt")), string.Empty, Token);

        tag.Should().Be("\"3-a\"");
        sent.Should().Contain(partsFrom == 1 ? "o" : "one");
        meter.Waits.Should().NotBeEmpty().And.AllBeEquivalentTo(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Upload_WhileItWaitsForTheServer_LeavesTheFileToItsProgram()
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "one");
        var requests = 0;
        using var handler = new AnsweringHandler(_ =>
        {
            requests++;
            return requests == 1 ? Refusal(TimeSpan.FromSeconds(1)) : Answer(HttpStatusCode.PreconditionFailed, "text/plain", string.Empty);
        });
        var meter = new ActingMeter
        {
            // As a compiler does: nobody else may have the file open. Then it is another file, which must not be sent as this one.
            OnWait = () =>
            {
                using var program = new FileStream(fixture.PathOf("a.txt"), FileMode.Create, FileAccess.Write, FileShare.None);
                program.Write("rebuilt"u8);
            },
        };
        using var server = Server(handler, fixture, meter);
        var upload = () => server.UploadAsync("a.txt", new FileInfo(fixture.PathOf("a.txt")), string.Empty, Token);

        await upload.Should().ThrowAsync<SyncException>();
        requests.Should().Be(1);
    }

    [Fact]
    public async Task Upload_WhenTheFileBecomesShorter_StopsThisFileOnly()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, TransferBufferBytes = 4096 });
        fixture.Write("a.txt", new string('a', 1_000_000));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var receiving = ReceiveAsync(listener);
        var meter = new ActingMeter
        {
            OnAdd = () =>
            {
                using var program = new FileStream(fixture.PathOf("a.txt"), FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
                program.SetLength(10);
            },
        };
        var address = new UriBuilder(Uri.UriSchemeHttp, IPAddress.Loopback.ToString(), ((IPEndPoint)listener.LocalEndpoint).Port).Uri;
        using (var server = new HttpSyncServer(new SocketsHttpHandler(), address, "ana", "password", fixture.Settings, fixture.Database, meter))
        {
            var upload = () => server.UploadAsync("a.txt", new FileInfo(fixture.PathOf("a.txt")), string.Empty, Token);

            // A real connection: the client of .NET turns some errors of a body into errors of the network.
            await upload.Should().ThrowAsync<SyncException>();
        }

        await receiving;
    }

    [Fact]
    public async Task Upload_WhenAProgramStillWritesInALargeFile_PublishesNothing()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, PartsFromBytes = 1 });
        fixture.Write("a.txt", "o");
        FileStream? program = null;
        var asked = new List<string>();
        using var handler = new AnsweringHandler(request =>
        {
            var name = $"{request.Method} {request.RequestUri?.PathAndQuery}";
            asked.Add(name);
            var isPart = name.Contains("offset", StringComparison.Ordinal);
            if (isPart && program is null)
            {
                program = new FileStream(fixture.PathOf("a.txt"), FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
                program.WriteByte((byte)'n');
                program.Flush();
            }

            return Answer(HttpStatusCode.OK, "application/json", $$"""{"id":"{{Guid.NewGuid()}}","received":{{(isPart ? 1 : 0)}},"size":1,"maximumPartBytes":100}""");
        });
        using var server = Server(handler, fixture);
        var upload = () => server.UploadAsync("a.txt", new FileInfo(fixture.PathOf("a.txt")), string.Empty, Token);

        // Windows may tell the new date of the file only once the program closes it: an unchanged date proves nothing there.
        // Linux tells it at once, and does not say that a program has the file open.
        await upload.Should().ThrowAsync<SyncException>();

        program.Should().NotBeNull();
        await (program?.DisposeAsync() ?? ValueTask.CompletedTask);
        asked.Should().NotContain(name => name.EndsWith("publish", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Upload_WhenTheBodyIsLong_AsksBeforeSendingIt()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, TransferBufferBytes = 4096 });
        fixture.Write("long.txt", new string('a', 10_000));
        fixture.Write("short.txt", "a");
        var asked = new Dictionary<string, bool?>(StringComparer.Ordinal);
        using var handler = new AnsweringHandler(request =>
        {
            asked[request.RequestUri?.AbsolutePath ?? string.Empty] = request.Headers.ExpectContinue;
            return Answer(HttpStatusCode.PreconditionFailed, "text/plain", string.Empty);
        });
        using var server = Server(handler, fixture);

        await server.UploadAsync("long.txt", new FileInfo(fixture.PathOf("long.txt")), string.Empty, Token);
        await server.UploadAsync("short.txt", new FileInfo(fixture.PathOf("short.txt")), string.Empty, Token);

        asked["/dav/long.txt"].Should().BeTrue("a refusal must not cost a full upload");
        asked["/dav/short.txt"].Should().NotBe(true);
    }

    [Fact]
    public async Task DeleteFolder_WhenTheServerAsksToWait_DecidesAgainAfterwards()
    {
        using var fixture = new EngineFixture();
        var requests = 0;
        using var handler = new AnsweringHandler(_ =>
        {
            requests++;
            return requests == 1 ? Refusal(TimeSpan.FromSeconds(1)) : Answer(HttpStatusCode.NoContent, "text/plain", string.Empty);
        });
        var meter = new ActingMeter();
        using var server = Server(handler, fixture, meter);

        // Another computer may have put a file in it during the wait.
        (await server.DeleteAsync("folder", string.Empty, Token)).Should().BeFalse();

        requests.Should().Be(1);
        meter.Waits.Should().ContainSingle();
    }

    [Fact]
    public async Task ReadSpace_WhenTheServerLimitsRequests_TellsItAtOnce()
    {
        using var fixture = new EngineFixture();
        using var handler = new AnsweringHandler(_ => Refusal(TimeSpan.FromMinutes(1)));
        using var server = Server(handler, fixture);
        var read = () => server.ReadSpaceAsync(Token);

        // Someone waits in front of the window that links the folder.
        await read.Should().ThrowAsync<ServerUnavailableException>();
    }

    [Fact]
    public async Task Upload_WhileTheFileIsSent_LetsItsProgramWriteInIt()
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "one");
        using var handler = new AnsweringHandler(request =>
        {
            using (var program = new FileStream(fixture.PathOf("a.txt"), FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
            {
                program.WriteByte((byte)'O');
            }

            var answer = Answer(HttpStatusCode.Created, "text/plain", string.Empty);
            answer.Headers.ETag = new EntityTagHeaderValue("\"3-a\"");
            return answer;
        });
        using var server = Server(handler, fixture);

        var tag = await server.UploadAsync("a.txt", new FileInfo(fixture.PathOf("a.txt")), string.Empty, Token);

        tag.Should().Be("\"3-a\"");
    }

    [Fact]
    public async Task Upload_WhenTooManyFilesAreHalfSent_LeavesTheOthersGoOn()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, PartsFromBytes = 1 });
        fixture.Write("a.txt", "one\u001b");
        using var handler = new AnsweringHandler(_ => Answer(HttpStatusCode.TooManyRequests, "application/problem+json", """{"title":"Too many \u001b[2Junfinished uploads."}"""));
        using var server = Server(handler, fixture);
        var upload = () => server.UploadAsync("a.txt", new FileInfo(fixture.PathOf("a.txt")), string.Empty, Token);

        // The words of the server go to a terminal, which would obey the escape character.
        (await upload.Should().ThrowAsync<SyncException>()).Which.Message.Should().Be("Too many ?[2Junfinished uploads.");
    }

    [Fact]
    public async Task GiveUpUploads_WhenAFileIsGone_FreesItsPlaceOnTheServer()
    {
        using var fixture = new EngineFixture();
        var (gone, there) = (Guid.NewGuid(), Guid.NewGuid());
        fixture.Database.Remember("gone.txt", gone, "1-1");
        fixture.Database.Remember("there.txt", there, "1-1");
        List<string> asked = [];
        using var handler = new AnsweringHandler(request =>
        {
            asked.Add($"{request.Method} {request.RequestUri?.AbsolutePath}");
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        using var server = Server(handler, fixture);

        await server.GiveUpUploadsAsync(path => path.StartsWith("gone", StringComparison.Ordinal), Token);

        asked.Should().Equal($"DELETE /dav-sync/uploads/{gone}");
        fixture.Database.Find("gone.txt").Should().BeNull();
        fixture.Database.Find("there.txt").Should().NotBeNull();
    }

    [Fact]
    public async Task Writes_WhenAProxyAnswers200ToEverything_AreNotBelieved()
    {
        using var fixture = new EngineFixture();
        using var handler = new AnsweringHandler(_ => Answer(HttpStatusCode.OK, "text/html", "<html></html>"));
        using var server = Server(handler, fixture);
        Func<Task<bool>>[] writes =
        [
            () => server.CreateFolderAsync("f", Token),
            () => server.DeleteAsync("a.txt", "\"1\"", Token),
            () => server.MoveAsync("a.txt", "b.txt", "\"1\"", Token),
        ];

        foreach (var write in writes)
        {
            await write.Should().ThrowAsync<ServerUnavailableException>();
        }
    }

    [Fact]
    public async Task Download_WhenTheBodyHasNoEnd_StopsPastTheLengthOfTheTag()
    {
        using var fixture = new EngineFixture();
        var target = fixture.Folder.NewIncomingFile();
        using var handler = new AnsweringHandler(request => (request.RequestUri?.AbsolutePath.StartsWith("/dav/", StringComparison.Ordinal) ?? false)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[10_000_000]) }
            : Answer(HttpStatusCode.OK, "application/json", """{"path":"a.txt","kind":"file","tag":"\"1-a\"","size":10}"""));
        using var server = Server(handler, fixture);

        var entry = await server.DownloadAsync("a.txt", "\"1-a\"", target, Token);

        entry.Should().BeNull();
        new FileInfo(target).Length.Should().BeLessThan(1_000_000);
    }

    // The connection is reset in the middle: nothing is wrong with the disk of the user.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnyAnswer_WhenTheConnectionIsReset_IsTheNetworkAndNotTheDisk(bool isDownload)
    {
        using var fixture = new EngineFixture();
        using var handler = new AnsweringHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new ResetStream()) { Headers = { ContentType = new("application/json") } } });
        using var server = Server(handler, fixture);
        Func<Task> read = isDownload
            ? async () => _ = await server.DownloadAsync("a.txt", "\"10-a\"", fixture.PathOf("a.part"), Token)
            : async () => _ = await server.ReadChangesAsync("1", Token);

        (await read.Should().ThrowAsync<ServerUnavailableException>()).Which.Problem.Should().Be(ServerProblem.Unreachable);
    }

    // Four large files already on their way from other computers must not stop everything else.
    [Theory]
    [InlineData(1024)]
    [InlineData(1)]
    public async Task Round_WhenTheServerTakesNoMoreUploads_TriesOneAndGoesOnWithTheRest(int partsFrom)
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, PartsFromBytes = partsFrom });
        var uploads = 0;
        fixture.Server.Put("there.txt", "to download");
        fixture.Server.Uploading = async () =>
        {
            uploads++;
            using var handler = new AnsweringHandler(request => request.Method == HttpMethod.Post
                ? Answer(HttpStatusCode.OK, "application/json", $$"""{"id":"{{Guid.NewGuid()}}","received":0,"size":3,"maximumPartBytes":100}""")
                : Answer(HttpStatusCode.TooManyRequests, "application/problem+json", """{"title":"Too many uploads at once."}"""));
            using var server = Server(handler, fixture);
            return await server.UploadAsync("a.txt", new FileInfo(fixture.PathOf("a.txt")), string.Empty, Token);
        };
        fixture.Write("a.txt", "one");
        fixture.Write("b.txt", "two");
        fixture.Write("c.txt", "six");

        var result = await fixture.RunAsync();

        uploads.Should().Be(1);
        result.Problems.Should().ContainSingle().Which.Path.Should().Be("a.txt");
        fixture.Read().Should().ContainKey("there.txt");
        fixture.Server.Uploading = null;
        await fixture.RunAsync();
        fixture.Server.Entries.Should().ContainKeys("a.txt", "b.txt", "c.txt");
    }

    private sealed class ResetStream : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new IOException("Unable to read data from the transport connection.");

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    private static HttpSyncServer Server(HttpMessageHandler handler, EngineFixture fixture, ITransferMeter? meter = null, Guid? share = null) =>
        new(handler, new Uri("https://cloud.example.org/"), "ana", "password", fixture.Settings, fixture.Database, meter ?? fixture.Meter) { Share = share };

    private static HttpResponseMessage Refusal(TimeSpan wait)
    {
        var refusal = Answer(HttpStatusCode.TooManyRequests, "application/problem+json", """{"title":"Too Many Requests"}""");
        refusal.Headers.RetryAfter = new RetryConditionHeaderValue(wait);
        return refusal;
    }

    // Takes all that comes, without ever answering.
    private static async Task ReceiveAsync(TcpListener listener)
    {
        using var client = await listener.AcceptTcpClientAsync(Token);
        try
        {
            await client.GetStream().CopyToAsync(Stream.Null, Token);
        }
        catch (IOException)
        {
            // The sender gives the file up in the middle, which is what the test expects.
        }
    }

    /// <summary>Notes the waits without waiting, and acts at chosen moments.</summary>
    private sealed class ActingMeter : ITransferMeter
    {
        public Action OnAdd { get; init; } = () => { };

        public Action OnWait { get; init; } = () => { };

        public List<TimeSpan> Waits { get; } = [];

        public void Add(long bytes) => OnAdd();

        public void Skip(long bytes) => OnAdd();

        public Task WaitAsync(TimeSpan time, CancellationToken cancellationToken)
        {
            Waits.Add(time);
            OnWait();
            return Task.CompletedTask;
        }
    }

    private static SyncRunner Runner(EngineFixture fixture, HttpSyncServer server, Action<SyncStatus> onStatus)
    {
        var executor = new SyncExecutor(fixture.Folder, server, fixture.Database, fixture.Settings, "PC", TimeProvider.System);
        var round = new SyncRound(fixture.Folder, fixture.Names, server, fixture.Database, executor, fixture.Meter, fixture.Settings, TimeProvider.System, NullLogger<SyncRound>.Instance);
        return new SyncRunner(round, server, fixture.Folder, fixture.Settings, TimeProvider.System, onStatus, NullLogger<SyncRunner>.Instance);
    }

    private static HttpResponseMessage Answer(HttpStatusCode status, string type, string body) => new(status) { Content = new StringContent(body, Encoding.UTF8, type) };

    private sealed class AnsweringHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = answer(request);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }
}
