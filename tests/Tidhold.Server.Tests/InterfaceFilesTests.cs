using AwesomeAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;

namespace Tidhold.Server.Tests;

public sealed class InterfaceFilesTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/files")]
    public async Task Page_WhenServed_AsksTheBrowserToCheckForANewRelease(string path)
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
        (response.Headers.CacheControl?.NoCache ?? false).Should().BeTrue("after an update the browser must load the new page, which names the new assets");
    }

    [Fact]
    public async Task Asset_WhenServed_IsKeptForTheDefaultDuration()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(AssetOf(factory), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
        (response.Headers.CacheControl?.Public ?? false).Should().BeTrue();
        (response.Headers.CacheControl?.MaxAge).Should().Be(TimeSpan.FromDays(365));
        response.Headers.GetValues("Cache-Control").Should().ContainSingle().Which.Should().Contain("immutable", "a hashed asset never changes under its name");
    }

    [Theory]
    [InlineData("pdf.worker", ".mjs", "text/javascript")]
    [InlineData("Foxit", ".pfb", "application/octet-stream")]
    [InlineData("Adobe-Japan1", ".bcmap", "application/octet-stream")]
    public async Task DocumentViewerFile_WhenServed_HasATypeTheBrowserAccepts(string start, string extension, string type)
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(ViewerFileOf(factory, start, extension), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
        (response.Content.Headers.ContentType?.MediaType).Should().Be(type, "an unknown extension would get the page of the interface instead of the file");
    }

    [Fact]
    public async Task Asset_WhenTheDurationIsConfigured_IsKeptForThatDuration()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Interface:AssetCacheDuration"] = "1.00:00:00",
        });
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(AssetOf(factory), TestContext.Current.CancellationToken);

        (response.Headers.CacheControl?.MaxAge).Should().Be(TimeSpan.FromDays(1));
    }

    [Fact]
    public void Start_WhenTheAssetDurationIsZero_StopsWithTheSettingName()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Interface:AssetCacheDuration"] = "00:00:00",
        });

        var start = () => factory.CreateClient();

        start.Should().Throw<Exception>().Which.ToString().Should().Contain("Tidhold:Interface:AssetCacheDuration");
    }

    [Fact]
    public async Task Robots_WhenAskedWithoutSession_TellsCrawlersToStayOut()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/robots.txt", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK, "a private cloud has nothing for search engines");
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("Disallow: /");
    }

    [Fact]
    public async Task Manifest_WhenAskedWithoutSession_IsServedAsAWebAppManifest()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/manifest.webmanifest", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK, "a phone reads the manifest before anyone signs in, to offer the installation");
        (response.Content.Headers.ContentType?.MediaType).Should().Be("application/manifest+json");
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("\"start_url\": \"/\"");
    }

    [Fact]
    public async Task ServiceWorker_WhenAskedWithoutSession_IsCheckedOnEveryVisit()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/sw.js", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("text/javascript", "a browser registers a worker only from a script type");
        (response.Headers.CacheControl?.NoCache ?? false).Should().BeTrue("a new release must replace the worker, which names the files of its release");
    }

    private static Uri ViewerFileOf(TidholdServerFactory factory, string start, string extension)
    {
        var files = factory.Services.GetRequiredService<IWebHostEnvironment>().WebRootFileProvider;
        return FilesBelow(files, "assets")
            .Where(path => Path.GetFileName(path).StartsWith(start, StringComparison.Ordinal) && path.EndsWith(extension, StringComparison.Ordinal))
            .Select(path => new Uri($"/{path}", UriKind.Relative))
            .First();
    }

    private static IEnumerable<string> FilesBelow(IFileProvider files, string folder) =>
        files.GetDirectoryContents(folder).SelectMany(entry =>
            entry.IsDirectory ? FilesBelow(files, $"{folder}/{entry.Name}") : [$"{folder}/{entry.Name}"]);

    private static Uri AssetOf(TidholdServerFactory factory)
    {
        var assets = factory.Services.GetRequiredService<IWebHostEnvironment>().WebRootFileProvider.GetDirectoryContents("assets");
        var name = assets.First(file => file.Name.EndsWith(".js", StringComparison.Ordinal)).Name;
        return new Uri($"/assets/{name}", UriKind.Relative);
    }
}
