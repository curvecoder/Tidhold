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
    public async Task Thumbnail_WhenASandboxCommandIsSet_MakesTheThumbnailThroughIt()
    {
        var tools = Path.Combine(Path.GetTempPath(), "tidhold-sandbox-" + Guid.NewGuid().ToString("N"));
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Thumbnails:SandboxCommand"] = FakeSandbox.Create(tools, FakeSandbox.Behaviour.Runs),
        });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("photo.png", Png(600, 300));

        using var response = await ThumbnailAsync(ana, "photo.png");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await File.ReadAllTextAsync(Path.Combine(tools, FakeSandbox.CallFile), Token)).Should().Contain("--make-thumbnail");
        Directory.Delete(tools, recursive: true);
    }

    [Fact]
    public async Task Thumbnail_WhenTheMakerRunsLongerThanTheTimeout_StopsItAndAnswers415()
    {
        var tools = Path.Combine(Path.GetTempPath(), "tidhold-sandbox-" + Guid.NewGuid().ToString("N"));
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Thumbnails:SandboxCommand"] = FakeSandbox.Create(tools, FakeSandbox.Behaviour.Hangs),
            ["Tidhold:Thumbnails:Timeout"] = "00:00:02",
        });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("photo.png", Png(60, 30));
        var started = TimeProvider.System.GetTimestamp();

        using var response = await ThumbnailAsync(ana, "photo.png");

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        TimeProvider.System.GetElapsedTime(started).Should().BeLessThan(TimeSpan.FromSeconds(30));
        Directory.Delete(tools, recursive: true);
    }

    [Fact]
    public async Task Thumbnail_WhenTheProcessLeavesSomethingElseThanAWebPImage_Answers415AndCachesNothing()
    {
        var tools = Path.Combine(Path.GetTempPath(), "tidhold-sandbox-" + Guid.NewGuid().ToString("N"));
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Thumbnails:SandboxCommand"] = FakeSandbox.Create(tools, FakeSandbox.Behaviour.Forges),
        });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("photo.png", Png(60, 30));

        using var response = await ThumbnailAsync(ana, "photo.png");

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        Directory.Delete(tools, recursive: true);
    }

    [Fact]
    public async Task Thumbnail_WhenTheProcessCouldNotStart_IsTriedAgainOnceItCan()
    {
        var tools = Path.Combine(Path.GetTempPath(), "tidhold-sandbox-" + Guid.NewGuid().ToString("N"));
        var sandbox = FakeSandbox.Create(tools, FakeSandbox.Behaviour.Runs);
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Thumbnails:SandboxCommand"] = sandbox });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("photo.png", Png(60, 30));
        File.Move(sandbox, sandbox + ".away");
        using var refused = await ThumbnailAsync(ana, "photo.png");
        File.Move(sandbox + ".away", sandbox);

        using var response = await ThumbnailAsync(ana, "photo.png");

        refused.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Directory.Delete(tools, recursive: true);
    }

    [Fact]
    public async Task Thumbnail_WhenTheProcessFailedForTheSameFile_DoesNotRunItAgain()
    {
        var tools = Path.Combine(Path.GetTempPath(), "tidhold-sandbox-" + Guid.NewGuid().ToString("N"));
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Thumbnails:SandboxCommand"] = FakeSandbox.Create(tools, FakeSandbox.Behaviour.Forges),
        });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("photo.png", Png(60, 30));
        (await ThumbnailAsync(ana, "photo.png")).Dispose();
        File.Delete(Path.Combine(tools, FakeSandbox.CallFile));

        using var response = await ThumbnailAsync(ana, "photo.png");

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        File.Exists(Path.Combine(tools, FakeSandbox.CallFile)).Should().BeFalse("a file whose thumbnail failed must not keep the thumbnail process busy");
        Directory.Delete(tools, recursive: true);
    }

    [Fact]
    public async Task Thumbnail_WhenTheSandboxCouldNotStart_IsTriedAgain()
    {
        // The wrapper runs, and bubblewrap itself refuses: it exits with 1, whatever the image.
        var tools = Path.Combine(Path.GetTempPath(), "tidhold-sandbox-" + Guid.NewGuid().ToString("N"));
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Thumbnails:SandboxCommand"] = FakeSandbox.Create(tools, FakeSandbox.Behaviour.CannotStart),
        });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("photo.png", Png(60, 30));
        using var refused = await ThumbnailAsync(ana, "photo.png");
        FakeSandbox.Create(tools, FakeSandbox.Behaviour.Runs);

        using var response = await ThumbnailAsync(ana, "photo.png");

        refused.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Directory.Delete(tools, recursive: true);
    }

    [Fact]
    public async Task Start_WhenWorkFoldersAreLeftFromAStoppedServer_RemovesThem()
    {
        using var factory = new TidholdServerFactory();
        var leftover = Path.Combine(factory.DataDirectory, "cache", "work", "0123456789abcdef");
        Directory.CreateDirectory(leftover);
        await File.WriteAllTextAsync(Path.Combine(leftover, "source"), "a copy of someone's photo", Token);

        using var client = factory.CreateClient();
        var deadline = TimeProvider.System.GetTimestamp();
        while (Directory.Exists(leftover) && TimeProvider.System.GetElapsedTime(deadline) < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(50, Token);
        }

        Directory.Exists(leftover).Should().BeFalse();
    }

    [Theory]
    [InlineData("Tidhold:Thumbnails:SandboxCommand", "sandbox")]
    [InlineData("Tidhold:Thumbnails:Timeout", "00:00:00")]
    [InlineData("Tidhold:Thumbnails:OutputMaximumBytes", "0")]
    public void Start_WhenAThumbnailProcessSettingIsInvalid_StopsAndNamesIt(string setting, string value)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { [setting] = value });

        var start = () => factory.CreateClient();

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().Which.Message.Should().Contain(setting);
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
