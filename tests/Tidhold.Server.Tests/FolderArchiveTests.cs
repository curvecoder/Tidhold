using System.IO.Compression;
using System.Net;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>A folder downloaded as one zip archive, by its owner and through a public link.</summary>
public sealed class FolderArchiveTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Archive_WhenTheFolderHoldsSubfolders_ZipsEveryFileWithItsPath()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Album");
        await ana.CreateFolderAsync("Album/2026");
        await ana.CreateFolderAsync("Album/Empty");
        await ana.UploadFileAsync("Album/a.txt", [1, 2]);
        await ana.UploadFileAsync("Album/2026/b.txt", [3]);

        using var response = await ana.Api.Client.GetAsync(ArchiveUri("Album"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("application/zip");
        (response.Content.Headers.ContentDisposition?.FileNameStar).Should().Be("Album.zip");
        var entries = await ReadEntriesAsync(response);
        entries.Keys.Should().BeEquivalentTo("a.txt", "2026/", "2026/b.txt", "Empty/");
        entries["a.txt"].Should().Equal(1, 2);
        entries["2026/b.txt"].Should().Equal(3);
    }

    [Fact]
    public async Task Archive_WhenAFileIsOlderThanZipCanSay_StillHoldsEveryFile()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Album");
        await ana.UploadFileAsync("Album/a.txt", [1]);
        await ana.UploadFileAsync("Album/b.txt", [2]);
        var album = Directory.GetDirectories(factory.DataDirectory, "Album", SearchOption.AllDirectories).Single();
        File.SetLastWriteTimeUtc(Path.Combine(album, "a.txt"), new DateTime(1970, 1, 2, 0, 0, 0, DateTimeKind.Utc));

        using var response = await ana.Api.Client.GetAsync(ArchiveUri("Album"), Token);

        (await ReadEntriesAsync(response)).Keys.Should().BeEquivalentTo("a.txt", "b.txt");
    }

    [Fact]
    public async Task Archive_WhenTheFolderHoldsALinkToAnotherFolder_LeavesItOut()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Album");
        await ana.UploadFileAsync("Album/a.txt", [1]);
        var album = Directory.GetDirectories(factory.DataDirectory, "Album", SearchOption.AllDirectories).Single();
        var outside = Directory.CreateDirectory(Path.Combine(factory.DataDirectory, "outside")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(outside, "secret.txt"), [9], Token);
        var link = Path.Combine(album, "escape");
        await DirectoryLink.CreateAsync(link, outside, Token);
        try
        {
            using var response = await ana.Api.Client.GetAsync(ArchiveUri("Album"), Token);

            (await ReadEntriesAsync(response)).Keys.Should().BeEquivalentTo("a.txt");
        }
        finally
        {
            // Removes the link only. A recursive delete of the data directory refuses to walk through it.
            Directory.Delete(link);
        }
    }

    [Fact]
    public async Task Archive_WhenThePathIsAFile_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("a.txt", [1]);

        using var response = await ana.Api.Client.GetAsync(ArchiveUri("a.txt"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Archive_WhenSignedOut_Answers401()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(ArchiveUri("Album"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Archive_WhenTheHomeRootIsAsked_NamesTheArchiveAfterTheSetting()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("a.txt", [1]);

        using var response = await ana.Api.Client.GetAsync(ArchiveUri(string.Empty), Token);

        (response.Content.Headers.ContentDisposition?.FileNameStar).Should().Be("Files.zip");
    }

    [Fact]
    public async Task PublicArchive_WhenTheLinkIsForAFolder_ZipsItAndCountsOneDownload()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        await ana.CreateFolderAsync("Holidays/Beach");
        await ana.UploadFileAsync("Holidays/Beach/sea.jpg", [9]);
        var token = await ana.LinkAsync("Holidays", downloadLimit: 1);
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var first = await visitor.GetAsync(PublicArchiveUri(token), Token);
        using var second = await visitor.GetAsync(PublicArchiveUri(token), Token);

        (await ReadEntriesAsync(first)).Keys.Should().BeEquivalentTo("Beach/", "Beach/sea.jpg");
        (first.Content.Headers.ContentDisposition?.FileNameStar).Should().Be("Holidays.zip");
        second.StatusCode.Should().Be(HttpStatusCode.Gone);
    }

    [Fact]
    public async Task PublicPage_WhenTheLinkIsForAFolder_OffersTheWholeFolderAsAnArchive()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        await ana.CreateFolderAsync("Holidays/Beach");
        var token = await ana.LinkAsync("Holidays");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var root = await visitor.OpenAsync(token);
        using var beach = await visitor.OpenAsync(token, "Beach");

        (await root.TextAsync()).Should().Contain($"href=\"/s/{token}/archive\"");
        (await beach.TextAsync()).Should().Contain($"href=\"/s/{token}/archive?path=Beach\"");
    }

    [Fact]
    public async Task PublicArchive_WhenTheLinkHasAPassword_RefusesBeforeItIsEntered()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        var token = await ana.LinkAsync("Holidays", password: "correct horse");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await visitor.GetAsync(PublicArchiveUri(token), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task PublicArchive_WhenTheLinkIsForAFile_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await visitor.GetAsync(PublicArchiveUri(token), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static Uri ArchiveUri(string path) => new($"/api/files/archive?path={Uri.EscapeDataString(path)}", UriKind.Relative);

    private static Uri PublicArchiveUri(string token) => new($"/s/{token}/archive", UriKind.Relative);

    private static async Task<Dictionary<string, byte[]>> ReadEntriesAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var bytes = await response.Content.ReadAsByteArrayAsync(Token);
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var entry in archive.Entries)
        {
            using var content = new MemoryStream();
            await using (var stream = await entry.OpenAsync(Token))
            {
                await stream.CopyToAsync(content, Token);
            }

            entries[entry.FullName] = content.ToArray();
        }

        return entries;
    }
}
