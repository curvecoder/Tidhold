using System.Net;
using System.Net.Http.Headers;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>Photos, videos and music played in the browser, in the interface and through public links (ADR 0033).</summary>
public sealed class MediaTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Media_WhenTheFileIsAPhoto_ServesItInlineAsAnImage()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("sea.jpg", [0xFF, 0xD8, 0xFF, 1]);

        using var response = await ana.Api.Client.GetAsync(new Uri("/api/files/media?path=sea.jpg", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("image/jpeg");
        (response.Content.Headers.ContentDisposition?.DispositionType).Should().Be("inline");
        response.Headers.GetValues("X-Content-Type-Options").Should().ContainSingle("nosniff");
    }

    [Fact]
    public async Task Media_WhenARangeIsAsked_AnswersThePart()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("song.mp3", [1, 2, 3, 4, 5]);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/files/media?path=song.mp3", UriKind.Relative));
        request.Headers.Range = new RangeHeaderValue(1, 2);

        using var response = await ana.Api.Client.SendAsync(request, Token);

        response.StatusCode.Should().Be(HttpStatusCode.PartialContent);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("audio/mpeg");
        (await response.Content.ReadAsByteArrayAsync(Token)).Should().Equal(2, 3);
    }

    [Theory]
    [InlineData("page.html")]
    [InlineData("drawing.svg")]
    [InlineData("notes.txt")]
    public async Task Media_WhenTheFileIsNotAPlayableType_Answers415(string name)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync(name, [1]);

        using var response = await ana.Api.Client.GetAsync(new Uri($"/api/files/media?path={name}", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task Capabilities_WhenRead_ListsTheMediaTypes()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var capabilities = await ana.GetJsonAsync("/api/previews/capabilities");

        capabilities.GetProperty("mediaTypes").GetProperty(".mp4").GetString().Should().Be("video/mp4");
    }

    [Fact]
    public async Task LinkMedia_WhenTheLinkIsForAFolder_ServesThePhotoInline()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        await ana.UploadFileAsync("Holidays/sea.jpg", [0xFF, 0xD8, 7]);
        var token = await ana.LinkAsync("Holidays");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await visitor.GetAsync(new Uri($"/s/{token}/media?path=sea.jpg", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("image/jpeg");
        (await response.Content.ReadAsByteArrayAsync(Token)).Should().Equal(0xFF, 0xD8, 7);
    }

    [Fact]
    public async Task LinkThumbnail_WhenTheLinkIsForAFolder_AnswersAWebp()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        await ana.UploadFileAsync("Holidays/sea.png", ThumbnailTests.Png(60, 30));
        var token = await ana.LinkAsync("Holidays");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await visitor.GetAsync(new Uri($"/s/{token}/thumbnail?path=sea.png", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("image/webp");
    }

    [Fact]
    public async Task LinkMedia_WhenServed_AsksCachesToKeepNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        await ana.UploadFileAsync("Holidays/sea.jpg", [1]);
        var token = await ana.LinkAsync("Holidays");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await visitor.GetAsync(new Uri($"/s/{token}/media?path=sea.jpg", UriKind.Relative), Token);

        (response.Headers.CacheControl?.NoStore).Should().BeTrue();
    }

    [Fact]
    public async Task LinkThumbnail_WhenTheLinkHasADownloadLimit_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        await ana.UploadFileAsync("Holidays/sea.png", ThumbnailTests.Png(60, 30));
        var token = await ana.LinkAsync("Holidays", downloadLimit: 3);
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await visitor.GetAsync(new Uri($"/s/{token}/thumbnail?path=sea.png", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task LinkMedia_WhenTheLinkHasADownloadLimit_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        await ana.UploadFileAsync("Holidays/sea.jpg", [1]);
        var token = await ana.LinkAsync("Holidays", downloadLimit: 3);
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await visitor.GetAsync(new Uri($"/s/{token}/media?path=sea.jpg", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task LinkMedia_ThroughADropLink_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        await ana.UploadFileAsync("Party/sea.jpg", [1]);
        using var created = await ana.CreateLinkAsync(new { path = "Party", expiresAt = DateTimeOffset.UtcNow.AddDays(1), drop = true });
        var token = (await created.ReadJsonAsync(Token)).GetProperty("token").GetString();
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var media = await visitor.GetAsync(new Uri($"/s/{token}/media?path=sea.jpg", UriKind.Relative), Token);
        using var thumbnail = await visitor.GetAsync(new Uri($"/s/{token}/thumbnail?path=sea.jpg", UriKind.Relative), Token);

        media.StatusCode.Should().Be(HttpStatusCode.NotFound);
        thumbnail.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task LinkPage_WhenTheFolderHoldsAPhoto_ShowsItsThumbnailAndOpensItInTheBrowser()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        await ana.UploadFileAsync("Holidays/sea.jpg", [1]);
        var token = await ana.LinkAsync("Holidays");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var page = await visitor.OpenAsync(token);
        var html = await page.TextAsync();

        html.Should().Contain($"/s/{token}/thumbnail?path=sea.jpg").And.Contain($"/s/{token}/media?path=sea.jpg");
    }
}
