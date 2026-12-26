using System.Net;
using System.Text;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Files;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>Entity tags and the writes they make conditional, over WebDAV and the files API (ADR 0044).</summary>
public sealed class WebDavConditionalWriteTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Get_OfAFile_SendsTheEntityTagThatPropfindGives()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/db.kdbx", UriKind.Relative), new StringContent("first"), Token)).Dispose();

        using var get = await client.GetAsync(new Uri("/dav/db.kdbx", UriKind.Relative), Token);
        using var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/dav/db.kdbx"), Token);
        using var listing = await client.SendAsync(Propfind("/dav/db.kdbx", "0"), Token);

        var tag = get.Headers.ETag;
        tag.Should().NotBeNull();
        tag.IsWeak.Should().BeFalse();
        head.Headers.ETag.Should().Be(tag);
        (await EntityTagsAsync(listing)).Should().Equal(tag.Tag);
    }

    [Fact]
    public async Task Put_WhenTheContentChanges_ChangesTheEntityTag()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/db.kdbx", UriKind.Relative), new StringContent("first"), Token)).Dispose();
        var before = await TagOfAsync(client, "/dav/db.kdbx");

        (await client.PutAsync(new Uri("/dav/db.kdbx", UriKind.Relative), new StringContent("second version"), Token)).Dispose();

        (await TagOfAsync(client, "/dav/db.kdbx")).Should().NotBe(before);
    }

    [Fact]
    public async Task Put_WhenIfMatchNamesTheCurrentTag_ReplacesTheFileAndSendsTheNewTag()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/db.kdbx", UriKind.Relative), new StringContent("first"), Token)).Dispose();
        var tag = await TagOfAsync(client, "/dav/db.kdbx");

        using var response = await client.SendAsync(Conditional(HttpMethod.Put, "/dav/db.kdbx", "second version", ifMatch: tag), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.Headers.ETag.Should().NotBeNull();
        response.Headers.ETag.Tag.Should().Be(await TagOfAsync(client, "/dav/db.kdbx"));
        (await client.GetStringAsync(new Uri("/dav/db.kdbx", UriKind.Relative), Token)).Should().Be("second version");
    }

    [Fact]
    public async Task Put_WhenAnotherClientChangedTheFileSinceItWasRead_Returns412AndKeepsTheirContent()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var laptop = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var phone = await DeviceAsync(factory, ana, "ana", "Phone");
        (await laptop.PutAsync(new Uri("/dav/db.kdbx", UriKind.Relative), new StringContent("first"), Token)).Dispose();
        var readByLaptop = await TagOfAsync(laptop, "/dav/db.kdbx");
        (await phone.PutAsync(new Uri("/dav/db.kdbx", UriKind.Relative), new StringContent("from the phone"), Token)).Dispose();

        using var response = await laptop.SendAsync(Conditional(HttpMethod.Put, "/dav/db.kdbx", "from the laptop", ifMatch: readByLaptop), Token);

        response.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        (await laptop.GetStringAsync(new Uri("/dav/db.kdbx", UriKind.Relative), Token)).Should().Be("from the phone");
    }

    [Fact]
    public async Task Put_WhenIfMatchIsWeak_Returns412()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/db.kdbx", UriKind.Relative), new StringContent("first"), Token)).Dispose();
        var tag = await TagOfAsync(client, "/dav/db.kdbx");

        using var response = await client.SendAsync(Conditional(HttpMethod.Put, "/dav/db.kdbx", "second", ifMatch: "W/" + tag), Token);

        response.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
    }

    [Fact]
    public async Task Put_WhenIfMatchNamesAFileThatIsMissing_Returns412AndCreatesNothing()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");

        using var response = await client.SendAsync(Conditional(HttpMethod.Put, "/dav/db.kdbx", "content", ifMatch: "*"), Token);
        using var missing = await client.GetAsync(new Uri("/dav/db.kdbx", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Put_WithIfNoneMatchStar_CreatesANewFileButRefusesToReplaceOne()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");

        using var created = await client.SendAsync(Conditional(HttpMethod.Put, "/dav/db.kdbx", "first", ifNoneMatch: "*"), Token);
        using var refused = await client.SendAsync(Conditional(HttpMethod.Put, "/dav/db.kdbx", "second", ifNoneMatch: "*"), Token);

        created.StatusCode.Should().Be(HttpStatusCode.Created);
        refused.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        (await client.GetStringAsync(new Uri("/dav/db.kdbx", UriKind.Relative), Token)).Should().Be("first");
    }

    [Fact]
    public async Task Put_WhenTheFileIsLocked_IsRefusedEvenWithTheCurrentTag()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var laptop = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var phone = await DeviceAsync(factory, ana, "ana", "Phone");
        (await laptop.PutAsync(new Uri("/dav/db.kdbx", UriKind.Relative), new StringContent("first"), Token)).Dispose();
        var tag = await TagOfAsync(phone, "/dav/db.kdbx");
        using var locked = await laptop.SendAsync(Lock("/dav/db.kdbx"), Token);

        using var response = await phone.SendAsync(Conditional(HttpMethod.Put, "/dav/db.kdbx", "second", ifMatch: tag), Token);

        locked.IsSuccessStatusCode.Should().BeTrue();
        response.StatusCode.Should().Be((HttpStatusCode)423);
    }

    [Fact]
    public async Task Put_WhenIfMatchIsStale_KeepsNoVersionOfTheFile()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "Laptop");
        (await client.PutAsync(new Uri("/dav/db.kdbx", UriKind.Relative), new StringContent("first"), Token)).Dispose();

        using var response = await client.SendAsync(Conditional(HttpMethod.Put, "/dav/db.kdbx", "second", ifMatch: "\"stale\""), Token);
        var versions = await ana.GetJsonAsync($"/api/files/versions?path={Uri.EscapeDataString("db.kdbx")}");

        response.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        versions.GetProperty("versions").EnumerateArray().Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_WhenIfMatchNamesAnOlderTag_Returns412AndKeepsTheFile()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/db.kdbx", UriKind.Relative), new StringContent("first"), Token)).Dispose();

        using var refused = await client.SendAsync(Conditional(HttpMethod.Delete, "/dav/db.kdbx", content: null, ifMatch: "\"stale\""), Token);
        var tag = await TagOfAsync(client, "/dav/db.kdbx");
        using var deleted = await client.SendAsync(Conditional(HttpMethod.Delete, "/dav/db.kdbx", content: null, ifMatch: tag), Token);

        refused.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Delete_WhenAReplaceHoldsTheFile_WaitsForItAndRefusesTheTagItReplaced()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "Laptop");
        (await client.PutAsync(new Uri("/dav/db.kdbx", UriKind.Relative), new StringContent("first"), Token)).Dispose();
        var tag = await TagOfAsync(client, "/dav/db.kdbx");
        var onDisk = Path.Combine(factory.DataDirectory, "files", "homes", ana.UserId.ToString("N"), "db.kdbx");
        var gate = factory.Services.GetRequiredService<FileReplaceGate>();

        Task<HttpResponseMessage> deleting;
        using (await gate.EnterAsync(ana.UserId, "db.kdbx", Token))
        {
            deleting = client.SendAsync(Conditional(HttpMethod.Delete, "/dav/db.kdbx", content: null, ifMatch: tag), Token);
            var finishedWhileHeld = await Task.WhenAny(deleting, Task.Delay(TimeSpan.FromMilliseconds(500), Token)) == deleting;
            finishedWhileHeld.Should().BeFalse("a delete must wait for the replace that holds the file");
            await File.WriteAllTextAsync(onDisk, "second version", Token);
            File.SetLastWriteTimeUtc(onDisk, DateTime.UtcNow.AddMinutes(1));
        }

        using var deleted = await deleting;

        deleted.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        (await File.ReadAllTextAsync(onDisk, Token)).Should().Be("second version");
    }

    [Fact]
    public async Task Copy_WhenAFolderTakesTheNameMeanwhile_LeavesTheSharesOfThatFolder()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "Laptop");
        (await ana.UploadAsync("report.txt")).Dispose();
        await ana.CreateFolderAsync("Photos");
        var share = await ana.ShareAsync("Photos");
        var home = Path.Combine(factory.DataDirectory, "files", "homes", ana.UserId.ToString("N"));
        Directory.Move(Path.Combine(home, "Photos"), Path.Combine(home, "aside"));
        var gate = factory.Services.GetRequiredService<FileReplaceGate>();

        Task<HttpResponseMessage> copying;
        using (await gate.EnterAsync(ana.UserId, "/", Token))
        {
            // The copy found the name free and waits for its turn. The folder comes back, with the share it has in the database.
            copying = client.SendAsync(Transfer("COPY", "/dav/report.txt", "/dav/Photos", overwrite: false), Token);
            var finishedWhileHeld = await Task.WhenAny(copying, Task.Delay(TimeSpan.FromMilliseconds(500), Token)) == copying;
            finishedWhileHeld.Should().BeFalse("a copy must wait for the change that holds the home");
            Directory.Move(Path.Combine(home, "aside"), Path.Combine(home, "Photos"));
        }

        using var copied = await copying;

        copied.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        (await ana.GetJsonAsync("/api/shares")).EnumerateArray().Select(entry => entry.GetProperty("id").GetGuid()).Should().Equal(share);
    }

    [Theory]
    [InlineData("DELETE")]
    [InlineData("MOVE")]
    public async Task Write_WhenIfMatchNamesTheTagOfAFolder_Returns412BecauseTheTagDoesNotCoverItsContent(string method)
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.SendAsync(new HttpRequestMessage(new HttpMethod("MKCOL"), "/dav/Vault"), Token)).Dispose();
        (await client.PutAsync(new Uri("/dav/Vault/db.kdbx", UriKind.Relative), new StringContent("first"), Token)).Dispose();
        using var listing = await client.SendAsync(Propfind("/dav/Vault", "0"), Token);
        var tag = (await EntityTagsAsync(listing)).Single();
        using var request = string.Equals(method, "MOVE", StringComparison.Ordinal) ? Transfer(method, "/dav/Vault", "/dav/Moved", overwrite: null) : new HttpRequestMessage(HttpMethod.Delete, "/dav/Vault");
        request.Headers.TryAddWithoutValidation("If-Match", tag);

        using var response = await client.SendAsync(request, Token);
        using var kept = await client.GetAsync(new Uri("/dav/Vault/db.kdbx", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        kept.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Delete_WhenIfMatchIsAStarOnAFolder_DeletesIt()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.SendAsync(new HttpRequestMessage(new HttpMethod("MKCOL"), "/dav/Vault"), Token)).Dispose();

        using var response = await client.SendAsync(Conditional(HttpMethod.Delete, "/dav/Vault", content: null, ifMatch: "*"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData("Download")]
    [InlineData("Upload")]
    public async Task Content_WhenItCarriesAnEntityTag_AsksProxiesNotToTransformIt(string route)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var uploaded = await ana.UploadAsync("notes.txt");
        using var download = await ana.DownloadAsync("notes.txt");

        var answer = string.Equals(route, "Upload", StringComparison.Ordinal) ? uploaded : download;

        answer.Headers.ETag.Should().NotBeNull();
        answer.Headers.CacheControl.Should().NotBeNull();
        answer.Headers.CacheControl.NoTransform.Should().BeTrue();
    }

    [Theory]
    [InlineData("MOVE")]
    [InlineData("COPY")]
    public async Task Transfer_WhenIfMatchNamesAnOlderTag_Returns412AndChangesNothing(string method)
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/db.kdbx", UriKind.Relative), new StringContent("first"), Token)).Dispose();
        using var request = Transfer(method, "/dav/db.kdbx", "/dav/copy.kdbx", overwrite: null);
        request.Headers.TryAddWithoutValidation("If-Match", "\"stale\"");

        using var response = await client.SendAsync(request, Token);
        using var target = await client.GetAsync(new Uri("/dav/copy.kdbx", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        target.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DownloadFromTheFilesApi_WhenTheFileIsReadOverWebDavToo_SendsTheSameTag()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "Laptop");
        (await ana.UploadAsync("notes.txt")).Dispose();

        using var download = await ana.DownloadAsync("notes.txt");

        download.Headers.ETag.Should().NotBeNull();
        download.Headers.ETag.Tag.Should().Be(await TagOfAsync(client, "/dav/notes.txt"));
    }

    [Fact]
    public async Task UploadFromTheFilesApi_WhenIfMatchNamesAnOlderTag_Returns412AndKeepsTheFile()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("notes.txt")).Dispose();

        using var refused = await ReplaceAsync(ana, "notes.txt", [9, 9, 9, 9], "\"stale\"");
        using var download = await ana.DownloadAsync("notes.txt");

        refused.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        (await download.Content.ReadAsByteArrayAsync(Token)).Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task UploadFromTheFilesApi_WhenIfMatchNamesTheCurrentTag_ReplacesTheFileAndSendsTheNewTag()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("notes.txt")).Dispose();
        string? tag;
        using (var first = await ana.DownloadAsync("notes.txt"))
        {
            tag = first.Headers.ETag?.Tag;
        }

        using var replaced = await ReplaceAsync(ana, "notes.txt", [9, 9, 9, 9], tag ?? string.Empty);
        using var download = await ana.DownloadAsync("notes.txt");

        replaced.StatusCode.Should().Be(HttpStatusCode.Created);
        replaced.Headers.ETag.Should().Be(download.Headers.ETag);
        (await download.Content.ReadAsByteArrayAsync(Token)).Should().Equal(9, 9, 9, 9);
    }

    private static Task<HttpResponseMessage> ReplaceAsync(ShareTestSession session, string path, byte[] content, string ifMatch)
    {
        var body = new ByteArrayContent(content);
        return session.Api.SendContentAsync(
            HttpMethod.Put,
            $"/api/files/content?path={Uri.EscapeDataString(path)}&overwrite=true",
            body,
            Token,
            headers => headers.TryAddWithoutValidation("If-Match", ifMatch));
    }

    private static HttpRequestMessage Conditional(HttpMethod method, string path, string? content, string? ifMatch = null, string? ifNoneMatch = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (content is not null)
        {
            request.Content = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
        }

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        if (ifNoneMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);
        }

        return request;
    }

    private static async Task<string> TagOfAsync(HttpClient client, string path)
    {
        using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, path), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return response.Headers.ETag?.Tag ?? string.Empty;
    }

    private static async Task<HttpClient> SignedInDavClientAsync(TidholdServerFactory factory, string userName)
    {
        using var session = await ShareTestSession.SignInAsync(factory, userName);
        return await DeviceAsync(factory, session, userName, "Laptop");
    }
}
