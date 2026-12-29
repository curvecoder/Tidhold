using System.Net;
using System.Net.Http.Headers;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

/// <summary>Drop links: a visitor without an account sends files into a folder without seeing it (ADR 0032).</summary>
public sealed class PublicLinkDropTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Drop_WhenAVisitorSendsFiles_PutsThemInTheFolder()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        var token = await DropLinkAsync(ana, "Party");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await SendAsync(visitor, token, ("one.jpg", [1, 2]), ("two.jpg", [3]));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.TextAsync()).Should().Contain("two.jpg");
        (await ana.NamesAsync("Party")).Should().BeEquivalentTo("one.jpg", "two.jpg");
    }

    [Fact]
    public async Task Drop_WhenANameIsTaken_KeepsBothFiles()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        await ana.UploadFileAsync("Party/one.jpg", [9]);
        var token = await DropLinkAsync(ana, "Party");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await SendAsync(visitor, token, ("one.jpg", [1]));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ana.NamesAsync("Party")).Should().BeEquivalentTo("one.jpg", "one (2).jpg");
    }

    [Fact]
    public async Task Drop_WhenAVisitorSendsFiles_NotesThemForTheOwnersDevices()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        await ana.UploadFileAsync("Party/one.jpg", [9]);
        var token = await DropLinkAsync(ana, "Party");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await SendAsync(visitor, token, ("one.jpg", [1]), ("two.jpg", [3]));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var scope = factory.Services.CreateScope();
        var paths = scope.ServiceProvider.GetRequiredService<TidholdDbContext>().FileChanges.Select(change => change.Path).ToList();
        paths.Should().Contain(["Party/one (2).jpg", "Party/two.jpg"]);
    }

    [Fact]
    public async Task Open_WhenTheLinkIsADropLink_ShowsTheFormWithoutTheFiles()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        await ana.UploadFileAsync("Party/secret.txt", [1]);
        var token = await DropLinkAsync(ana, "Party");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var page = await visitor.OpenAsync(token);
        var html = await page.TextAsync();

        html.Should().Contain("type=\"file\"").And.NotContain("secret.txt");
    }

    [Fact]
    public async Task Download_ThroughADropLink_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        await ana.UploadFileAsync("Party/secret.txt", [1]);
        var token = await DropLinkAsync(ana, "Party");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var download = await visitor.DownloadAsync(token, "secret.txt");
        using var archive = await visitor.GetAsync(new Uri($"/s/{token}/archive", UriKind.Relative), Token);

        download.StatusCode.Should().Be(HttpStatusCode.NotFound);
        archive.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Drop_ThroughALinkToRead_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        var token = await ana.LinkAsync("Party");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await SendAsync(visitor, token, ("one.jpg", [1]));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ana.NamesAsync("Party")).Should().BeEmpty();
    }

    [Fact]
    public async Task Drop_WhenTheFilesPassTheLimitOfTheLink_RefusesThemAndKeepsNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        var token = await DropLinkAsync(ana, "Party", limitMegabytes: 1);
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await SendAsync(visitor, token, ("big.bin", new byte[(1024 * 1024) + 1]));

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        (await ana.NamesAsync("Party")).Should().BeEmpty();
    }

    [Fact]
    public async Task Drop_FromAnotherSite_Answers403()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        var token = await DropLinkAsync(ana, "Party");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await SendAsync(visitor, token, "cross-site", ("one.jpg", [1]));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ana.NamesAsync("Party")).Should().BeEmpty();
    }

    [Fact]
    public async Task Drop_WhenThePasswordWasNotEntered_Answers403()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        var token = await DropLinkAsync(ana, "Party", password: "correct horse");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await SendAsync(visitor, token, ("one.jpg", [1]));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ana.NamesAsync("Party")).Should().BeEmpty();
    }

    [Fact]
    public async Task CreateLink_WhenADropLinkIsAskedForAFile_Returns400()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);

        using var response = await ana.CreateLinkAsync(new { path = "report.pdf", expiresAt = DateTimeOffset.UtcNow.AddDays(1), drop = true });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Links_WhenADropLinkReceivedFiles_ShowsItsKindAndTheBytesReceived()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        var token = await DropLinkAsync(ana, "Party");
        using var visitor = PublicLinkTestClient.Visitor(factory);
        (await SendAsync(visitor, token, ("one.jpg", [1, 2, 3]))).Dispose();

        var link = (await ana.LinksAsync())[0];

        link.GetProperty("isDrop").GetBoolean().Should().BeTrue();
        link.GetProperty("droppedBytes").GetInt64().Should().Be(3);
    }

    [Fact]
    public async Task Open_WhenTheVisitorAsksForFrench_WritesThePageInFrench()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        var token = await DropLinkAsync(ana, "Party");
        using var visitor = PublicLinkTestClient.Visitor(factory);
        visitor.DefaultRequestHeaders.AcceptLanguage.ParseAdd("fr-FR");

        using var page = await visitor.OpenAsync(token);
        var html = await page.TextAsync();

        html.Should().Contain("lang=\"fr\"").And.Contain("Envoyer");
    }

    [Fact]
    public async Task Drop_WhenAFileIsEmpty_RefusesTheSendAndKeepsNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        var token = await DropLinkAsync(ana, "Party");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await SendAsync(visitor, token, ("one.jpg", [1]), ("empty.txt", []));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ana.NamesAsync("Party")).Should().BeEmpty();
    }

    [Fact]
    public async Task Drop_WhenTheLinkReceivedItsMostFiles_RefusesMore()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:PublicLinks:MaximumDropFiles"] = "2",
            ["Tidhold:PublicLinks:MaximumDropFilesPerLink"] = "2",
        });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        var token = await DropLinkAsync(ana, "Party");
        using var visitor = PublicLinkTestClient.Visitor(factory);
        (await SendAsync(visitor, token, ("one.jpg", [1]), ("two.jpg", [2]))).Dispose();

        using var response = await SendAsync(visitor, token, ("three.jpg", [3]));

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        (await ana.NamesAsync("Party")).Should().BeEquivalentTo("one.jpg", "two.jpg");
    }

    [Fact]
    public async Task Drop_WhenTheNameIsDecomposed_StoresItComposedAndKeepsBothFiles()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        await ana.UploadFileAsync("Party/caf\u00e9.txt", [9]);
        var token = await DropLinkAsync(ana, "Party");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await SendAsync(visitor, token, ("cafe\u0301.txt", [1]));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ana.NamesAsync("Party")).Should().BeEquivalentTo("caf\u00e9.txt", "caf\u00e9 (2).txt");
    }

    [Fact]
    public async Task Drop_WhenTheSendHasNoLength_Answers411AndKeepsNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        var token = await DropLinkAsync(ana, "Party");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        // Without a length, the owner's quota could only be reserved as nothing, and two such sends would both pass it.
        using var response = await SendAsync(visitor, token, "same-origin", chunked: true, ("one.bin", new byte[600 * 1024]), ("two.bin", new byte[600 * 1024]));

        response.StatusCode.Should().Be(HttpStatusCode.LengthRequired);
        (await ana.NamesAsync("Party")).Should().BeEmpty();
        var uploads = Path.Combine(factory.DataDirectory, "files", ".uploads");
        (Directory.Exists(uploads) ? Directory.EnumerateFiles(uploads) : []).Should().BeEmpty();
    }

    [Fact]
    public async Task Drop_WhileTheOwnersHomeIsBeingMoved_Answers423AndKeepsNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        var token = await DropLinkAsync(ana, "Party");
        using var visitor = PublicLinkTestClient.Visitor(factory);
        var leases = factory.Services.GetRequiredService<HomeWriteLeases>();
        await leases.BlockAsync(ana.UserId, Token);

        // A file placed while the home is copied would land in the old folder, which the move then sets aside.
        using var response = await SendAsync(visitor, token, ("photo.jpg", [1, 2, 3]));
        leases.Unblock(ana.UserId);

        response.StatusCode.Should().Be(HttpStatusCode.Locked);
        (await ana.NamesAsync("Party")).Should().BeEmpty();
    }

    // A send of several gigabytes takes hours: what allowed it at its start may be gone at its end.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Drop_WhenTheOwnerIsDisabledOrTheFolderReplacedMeanwhile_KeepsNothingInTheOldPlace(bool isDisabled)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        var token = await DropLinkAsync(ana, "Party");
        using var visitor = PublicLinkTestClient.Visitor(factory);
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        Task<HttpResponseMessage> send;
        using (await scope.ServiceProvider.GetRequiredService<HomePathFollower>().HoldAsync(ana.UserId, Token))
        {
            send = SendAsync(visitor, token, ("photo.jpg", [1, 2, 3]));
            await Task.WhenAny(send, Task.Delay(TimeSpan.FromSeconds(1), Token));
            if (isDisabled)
            {
                await factory.DisableAsync(ana.UserId);
            }
            else
            {
                database.PublicLinks.Single().Path = "Elsewhere";
                await database.SaveChangesAsync(Token);
            }
        }

        using var response = await send;

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        Directory.EnumerateFiles(factory.DataDirectory, "photo.jpg", SearchOption.AllDirectories).Should().BeEmpty();
    }

    [Fact]
    public async Task Drop_WhenANameMakesThePathTooLong_RefusesItAndCountsOnlyWhatWasPlaced()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Files:MaximumPathLength"] = "20" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        var token = await DropLinkAsync(ana, "Party");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await SendAsync(visitor, token, ("a.jpg", [1, 2]), ("0123456789abcd.jpg", [3, 4, 5]));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ana.NamesAsync("Party")).Should().Equal("a.jpg");
        using var scope = factory.Services.CreateScope();
        var link = scope.ServiceProvider.GetRequiredService<TidholdDbContext>().PublicLinks.Single();
        (link.DroppedBytes, link.DroppedFiles).Should().Be((2, 1));
    }

    private static async Task<string> DropLinkAsync(ShareTestSession owner, string path, int? limitMegabytes = null, string? password = null)
    {
        using var response = await owner.CreateLinkAsync(new { path, password, expiresAt = DateTimeOffset.UtcNow.AddDays(1), drop = true, dropLimitMegabytes = limitMegabytes });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.TextAsync());
        return (await response.ReadJsonAsync(Token)).GetProperty("token").GetString() ?? string.Empty;
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient visitor, string token, params (string Name, byte[] Content)[] files) =>
        SendAsync(visitor, token, "same-origin", chunked: false, files);

    private static Task<HttpResponseMessage> SendAsync(HttpClient visitor, string token, string fetchSite, params (string Name, byte[] Content)[] files) =>
        SendAsync(visitor, token, fetchSite, chunked: false, files);

    private static async Task<HttpResponseMessage> SendAsync(HttpClient visitor, string token, string fetchSite, bool chunked, params (string Name, byte[] Content)[] files)
    {
        using var form = new MultipartFormDataContent();
        foreach (var (name, content) in files)
        {
            var part = new ByteArrayContent(content);
            part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(part, "files", name);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/s/{token}/drop", UriKind.Relative)) { Content = form };
        request.Headers.Add("Sec-Fetch-Site", fetchSite);
        request.Headers.TransferEncodingChunked = chunked;
        return await visitor.SendAsync(request, Token);
    }
}
