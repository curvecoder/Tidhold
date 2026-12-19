using System.Net;
using System.Net.Http.Headers;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Tidhold.Server.Tests;

/// <summary>Creating, listing and revoking public links, and what a visitor gets from them (ADR 0010).</summary>
public sealed class PublicLinkTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Download_WhenTheLinkIsForAFile_SendsItAsAnAttachment()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1, 2, 3]);
        var token = await ana.LinkAsync("report.pdf");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var page = await visitor.OpenAsync(token);
        using var download = await visitor.DownloadAsync(token);

        page.StatusCode.Should().Be(HttpStatusCode.OK);
        (await page.TextAsync()).Should().Contain("report.pdf");
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        (download.Content.Headers.ContentDisposition?.DispositionType).Should().Be("attachment");
        (download.Content.Headers.ContentType?.MediaType).Should().Be("application/octet-stream");
        (await download.Content.ReadAsByteArrayAsync(Token)).Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task Open_WhenThePageIsServed_ForbidsCachingIndexingAndReferrers()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var page = await visitor.OpenAsync(token);

        (page.Headers.CacheControl?.NoStore).Should().BeTrue();
        page.Headers.GetValues("X-Robots-Tag").Should().ContainSingle("noindex, nofollow");
        page.Headers.GetValues("Referrer-Policy").Should().ContainSingle("no-referrer");
        (page.Content.Headers.ContentType?.MediaType).Should().Be("text/html");
    }

    [Fact]
    public async Task Open_WhenANameHoldsMarkup_ShowsItAsText()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("a&b 'c'.txt", [1]);
        var token = await ana.LinkAsync("a&b 'c'.txt");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var page = await visitor.OpenAsync(token);

        (await page.TextAsync()).Should().Contain("a&amp;b &#x27;c&#x27;.txt");
    }

    [Fact]
    public async Task Open_WhenTheTokenIsUnknown_Answers404AndLogsItApartFromTheBannedEvents()
    {
        using var factory = new TidholdServerFactory();
        using (var visitor = PublicLinkTestClient.Visitor(factory))
        {
            using var page = await visitor.OpenAsync("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA");
            page.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (page.Content.Headers.ContentType?.MediaType).Should().Be("text/html");
        }

        var lines = await factory.StopAndReadSecurityLogAsync(Token);

        lines.Should().ContainSingle(line => line.Contains("event=public-link-not-found", StringComparison.Ordinal));
        lines.Should().NotContain(line => line.Contains("AAAAAAAAAAAAAAAAAAAAAAAA", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Open_WhenTheLinkExpired_Answers404()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new TidholdServerFactory(configureServices: services => services.AddSingleton<TimeProvider>(clock));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf", expiresAt: clock.GetUtcNow().AddHours(1));
        using var visitor = PublicLinkTestClient.Visitor(factory);

        clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
        using var page = await visitor.OpenAsync(token);

        page.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(91)]
    public async Task Create_WhenTheExpiryIsPastOrBeyondTheMaximum_Answers400(int days)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);

        using var response = await ana.CreateLinkAsync(new { path = "report.pdf", expiresAt = DateTimeOffset.UtcNow.AddDays(days), password = (string?)null, downloadLimit = (int?)null });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WhenThePasswordIsTooShort_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);

        using var response = await ana.CreateLinkAsync(new { path = "report.pdf", password = "short", expiresAt = DateTimeOffset.UtcNow.AddDays(1), downloadLimit = (int?)null });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("missing.pdf", HttpStatusCode.NotFound)]
    [InlineData("", HttpStatusCode.Conflict)]
    public async Task Create_WhenTheTargetIsMissingOrTheHome_IsRefused(string path, HttpStatusCode expected)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        using var response = await ana.CreateLinkAsync(new { path, expiresAt = DateTimeOffset.UtcNow.AddDays(1), password = (string?)null, downloadLimit = (int?)null });

        response.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task Create_WhenAskedThroughAShare_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");

        using var response = await ana.Api.PostAsync($"/api/links?share={share}", new { path = "", expiresAt = DateTimeOffset.UtcNow.AddDays(1), password = (string?)null, downloadLimit = (int?)null }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task List_WhenTheOwnerHasLinks_ShowsThemWithoutTheirTokens()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.UploadFileAsync("report.pdf", [1]);
        await ana.LinkAsync("report.pdf", password: "long enough", downloadLimit: 3);

        var links = await ana.LinksAsync();
        var others = await bob.LinksAsync();

        var link = links.EnumerateArray().Should().ContainSingle().Subject;
        link.GetProperty("path").GetString().Should().Be("report.pdf");
        link.GetProperty("hasPassword").GetBoolean().Should().BeTrue();
        link.GetProperty("downloadLimit").GetInt32().Should().Be(3);
        link.GetProperty("downloads").GetInt32().Should().Be(0);
        link.TryGetProperty("token", out _).Should().BeFalse();
        others.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Revoke_WhenTheOwnerDeletesTheLink_StopsItAtOnce()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf");
        var id = (await ana.LinksAsync())[0].GetProperty("id").GetGuid();
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var byOther = await bob.Api.DeleteAsync($"/api/links/{id}", Token);
        using var byOwner = await ana.Api.DeleteAsync($"/api/links/{id}", Token);
        using var page = await visitor.OpenAsync(token);

        byOther.StatusCode.Should().Be(HttpStatusCode.NotFound);
        byOwner.StatusCode.Should().Be(HttpStatusCode.NoContent);
        page.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Download_WhenTheLimitIsReached_Answers410()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf", downloadLimit: 1);
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var first = await visitor.DownloadAsync(token);
        using var second = await visitor.DownloadAsync(token);

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.Gone);
        (await ana.LinksAsync())[0].GetProperty("downloads").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task Download_WhenARangeIsAsked_SendsTheWholeFileAndCountsIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1, 2, 3, 4]);
        var token = await ana.LinkAsync("report.pdf", downloadLimit: 5);
        using var visitor = PublicLinkTestClient.Visitor(factory);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"/s/{token}/download", UriKind.Relative));
        request.Headers.Range = new RangeHeaderValue(1, null);

        using var response = await visitor.SendAsync(request, Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsByteArrayAsync(Token)).Should().Equal(1, 2, 3, 4);
        (await ana.LinksAsync())[0].GetProperty("downloads").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task Open_WhenTheOwnerIsDisabled_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf");
        await factory.DisableAsync(ana.UserId);
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var page = await visitor.OpenAsync(token);

        page.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Limits_WhenRead_GivesTheDefaultsTheInterfaceOffers()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:PublicLinks:DefaultLifetime"] = "3.00:00:00",
            ["Tidhold:PublicLinks:MaximumLifetime"] = "30.00:00:00",
        });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var limits = await ana.GetJsonAsync("/api/links/limits");

        limits.GetProperty("defaultDays").GetInt32().Should().Be(3);
        limits.GetProperty("maximumDays").GetInt32().Should().Be(30);
        limits.GetProperty("passwordMinimumLength").GetInt32().Should().Be(8);
    }


    [Fact]
    public async Task Open_WhenManyUnknownTokensComeFromOneAddress_DoesNotLockIt()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:SignInProtection:AddressMaxFailures"] = "2" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf");
        using var visitor = PublicLinkTestClient.Visitor(factory, "203.0.113.9");

        for (var attempt = 0; attempt < 5; attempt++)
        {
            (await visitor.OpenAsync($"BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB{attempt}")).Dispose();
        }

        using var page = await visitor.OpenAsync(token);

        page.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Open_WhenTheExpiryWasSentWithAnotherOffset_ExpiresAtThatInstant()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new TidholdServerFactory(configureServices: services => services.AddSingleton<TimeProvider>(clock));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf", expiresAt: clock.GetUtcNow().AddHours(1).ToOffset(TimeSpan.FromHours(14)));
        using var visitor = PublicLinkTestClient.Visitor(factory);

        clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
        using var page = await visitor.OpenAsync(token);

        page.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Download_WhenServed_ForbidsCachingAndIndexing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var download = await visitor.DownloadAsync(token);

        (download.Headers.CacheControl?.NoStore).Should().BeTrue();
        download.Headers.GetValues("X-Robots-Tag").Should().ContainSingle("noindex, nofollow");
    }

}
