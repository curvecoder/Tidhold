using System.Net;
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

    private static HttpSyncServer Server(HttpMessageHandler handler, EngineFixture fixture) =>
        new(handler, new Uri("https://cloud.example.org/"), "ana", "password", fixture.Settings, fixture.Database, fixture.Meter);

    private static SyncRunner Runner(EngineFixture fixture, HttpSyncServer server, Action<SyncStatus> onStatus)
    {
        var executor = new SyncExecutor(fixture.Folder, server, fixture.Database, fixture.Settings, "PC", TimeProvider.System);
        var round = new SyncRound(fixture.Folder, fixture.Names, server, fixture.Database, executor, fixture.Meter, fixture.Settings, TimeProvider.System, NullLogger<SyncRound>.Instance);
        return new SyncRunner(round, server, fixture.Folder, fixture.Settings, TimeProvider.System, onStatus, NullLogger<SyncRunner>.Instance);
    }

    private static HttpResponseMessage Answer(HttpStatusCode status, string type, string body) => new(status) { Content = new StringContent(body, Encoding.UTF8, type) };

    private sealed class AnsweringHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(answer(request));
    }
}
