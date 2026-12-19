using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AwesomeAssertions;
using NetVips;

namespace Tidhold.Server.Tests;

/// <summary>Thumbnails of stored images (ADR 0011).</summary>
public sealed class ThumbnailTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Thumbnail_WhenTheFileIsAnImage_AnswersAWebpWithinTheSetSize()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("photo.png", Png(600, 300));

        using var response = await ThumbnailAsync(ana, "photo.png");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("image/webp");
        using var thumbnail = Image.NewFromBuffer(await response.Content.ReadAsByteArrayAsync(Token));
        (thumbnail.Width, thumbnail.Height).Should().Be((256, 128));
    }

    [Fact]
    public async Task Thumbnail_WhenAskedAgainWithItsEntityTag_Answers304()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("photo.png", Png(60, 30));
        using var first = await ThumbnailAsync(ana, "photo.png");
        using var again = new HttpRequestMessage(HttpMethod.Get, ThumbnailUri("photo.png"));
        again.Headers.IfNoneMatch.Add(first.Headers.ETag ?? throw new InvalidOperationException("The first answer has no entity tag."));

        using var response = await ana.Api.Client.SendAsync(again, Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotModified);
    }

    [Fact]
    public async Task Thumbnail_WhenTheFileChanges_AnswersANewThumbnail()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("photo.png", Png(600, 300));
        (await ThumbnailAsync(ana, "photo.png")).Dispose();
        (await ana.Api.SendContentAsync(HttpMethod.Put, "/api/files/content?path=photo.png&overwrite=true", new ByteArrayContent(Png(300, 600)), Token)).Dispose();

        using var response = await ThumbnailAsync(ana, "photo.png");

        using var thumbnail = Image.NewFromBuffer(await response.Content.ReadAsByteArrayAsync(Token));
        (thumbnail.Width, thumbnail.Height).Should().Be((128, 256));
    }

    [Theory]
    [InlineData("drawing.png")]
    [InlineData("notes.txt")]
    public async Task Thumbnail_WhenTheFileIsNotAnAllowedImage_Answers415(string name)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync(name, Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' width='9' height='9'/>"));

        using var response = await ThumbnailAsync(ana, name);

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
    }

    [Theory]
    [InlineData("Tidhold:Thumbnails:MaximumPixels", "100")]
    [InlineData("Tidhold:Thumbnails:SourceMaximumBytes", "10")]
    public async Task Thumbnail_WhenTheImageIsAboveALimit_Answers415(string setting, string value)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { [setting] = value });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("photo.png", Png(20, 20));

        using var response = await ThumbnailAsync(ana, "photo.png");

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task Thumbnail_WhenTheImageIsInAShareWithReadRight_AnswersIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("holiday");
        await ana.UploadFileAsync("holiday/photo.png", Png(60, 30));
        var share = await ana.ShareAsync("holiday");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();

        using var own = await ThumbnailAsync(bob, "holiday/photo.png");
        using var shared = await bob.Api.Client.GetAsync(new Uri($"/api/files/thumbnail?path=photo.png&share={share}", UriKind.Relative), Token);

        own.StatusCode.Should().Be(HttpStatusCode.NotFound);
        shared.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Capabilities_WhenSignedIn_ListThePreviewableExtensions()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var capabilities = await ana.GetJsonAsync("/api/previews/capabilities");

        capabilities.GetProperty("thumbnailExtensions").EnumerateArray().Select(item => item.GetString()).Should().Contain([".jpg", ".png"]);
    }

    internal static byte[] Png(int width, int height)
    {
        using var image = Image.Black(width, height) + 128;
        return image.WriteToBuffer(".png");
    }

    private static Task<HttpResponseMessage> ThumbnailAsync(ShareTestSession session, string path) =>
        session.Api.Client.GetAsync(ThumbnailUri(path), Token);

    private static Uri ThumbnailUri(string path) => new($"/api/files/thumbnail?path={Uri.EscapeDataString(path)}", UriKind.Relative);
}
