using System.Net;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>Folder links, password-protected links and links that follow their target (ADR 0010).</summary>
public sealed class PublicLinkFolderAndPasswordTests
{
    private const string Password = "correct horse";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Open_WhenTheLinkIsForAFolder_ListsItAndServesItsFiles()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        await ana.CreateFolderAsync("Holidays/Beach");
        await ana.UploadFileAsync("Holidays/Beach/sea.jpg", [9]);
        var token = await ana.LinkAsync("Holidays");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var root = await visitor.OpenAsync(token);
        using var beach = await visitor.OpenAsync(token, "Beach");
        using var download = await visitor.DownloadAsync(token, "Beach/sea.jpg");

        (await root.TextAsync()).Should().Contain("Beach");
        (await beach.TextAsync()).Should().Contain("sea.jpg");
        (await download.Content.ReadAsByteArrayAsync(Token)).Should().Equal(9);
    }

    [Theory]
    [InlineData("../other.txt")]
    [InlineData("..")]
    [InlineData("/etc/passwd")]
    public async Task Download_WhenThePathLeavesTheFolder_Answers404(string path)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        await ana.UploadFileAsync("other.txt", [1]);
        var token = await ana.LinkAsync("Holidays");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await visitor.DownloadAsync(token, path);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Download_WhenTheLinkIsForAFileAndAPathIsGiven_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var response = await visitor.DownloadAsync(token, "x");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Open_WhenALinkHasAPassword_AsksForItAndRefusesTheDownload()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf", password: Password);
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var page = await visitor.OpenAsync(token);
        using var download = await visitor.DownloadAsync(token);

        var html = await page.TextAsync();
        html.Should().Contain("type=\"password\"");
        html.Should().NotContain("report.pdf");
        download.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Unlock_WhenThePasswordIsRight_LetsTheVisitorDownload()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf", password: Password);
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var unlock = await visitor.UnlockAsync(token, Password);
        using var download = await visitor.DownloadAsync(token);

        unlock.StatusCode.Should().Be(HttpStatusCode.SeeOther);
        (unlock.Headers.Location?.OriginalString).Should().Be($"/s/{token}");
        var cookie = unlock.Headers.GetValues("Set-Cookie").Should().ContainSingle().Subject;
        cookie.Should().StartWith("__Host-").And.Contain("httponly").And.Contain("secure").And.Contain("samesite=lax").And.Contain("path=/");
        download.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Unlock_WhenThePasswordIsWrong_Answers403AndLogsItWithoutTheToken()
    {
        using var factory = new TidholdServerFactory();
        string token;
        using (var ana = await ShareTestSession.SignInAsync(factory, "ana"))
        {
            await ana.UploadFileAsync("report.pdf", [1]);
            token = await ana.LinkAsync("report.pdf", password: Password);
            using var visitor = PublicLinkTestClient.Visitor(factory);

            using var unlock = await visitor.UnlockAsync(token, "wrong password");
            using var download = await visitor.DownloadAsync(token);

            unlock.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            download.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        var lines = await factory.StopAndReadSecurityLogAsync(Token);

        lines.Should().ContainSingle(line => line.Contains("event=public-link-password-failed", StringComparison.Ordinal));
        lines.Should().NotContain(line => line.Contains(token, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unlock_WhenTheAddressFailedTooOften_Answers429EvenWithTheRightPassword()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:SignInProtection:AddressMaxFailures"] = "2" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf", password: Password);
        using var visitor = PublicLinkTestClient.Visitor(factory, "203.0.113.7");

        (await visitor.UnlockAsync(token, "wrong one")).Dispose();
        (await visitor.UnlockAsync(token, "wrong two")).Dispose();
        using var response = await visitor.UnlockAsync(token, Password);

        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Unlock_WhenAnotherLinkHasTheSamePassword_KeepsThatLinkLocked()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("a.pdf", [1]);
        await ana.UploadFileAsync("b.pdf", [2]);
        var first = await ana.LinkAsync("a.pdf", password: Password);
        var second = await ana.LinkAsync("b.pdf", password: Password);
        using var visitor = PublicLinkTestClient.Visitor(factory);

        (await visitor.UnlockAsync(first, Password)).Dispose();
        using var download = await visitor.DownloadAsync(second);

        download.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Move_WhenTheLinkedFolderIsMoved_TheLinkFollowsIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        await ana.CreateFolderAsync("Archive");
        await ana.UploadFileAsync("Holidays/sea.jpg", [9]);
        var token = await ana.LinkAsync("Holidays");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        (await ana.MoveAsync("Holidays", "Archive/Holidays")).Dispose();
        using var download = await visitor.DownloadAsync(token, "sea.jpg");

        download.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ana.LinksAsync())[0].GetProperty("path").GetString().Should().Be("Archive/Holidays");
    }

    [Fact]
    public async Task Delete_WhenTheLinkedFileIsDeleted_RemovesTheLink()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        (await ana.DeleteAsync("report.pdf")).Dispose();
        await ana.UploadFileAsync("report.pdf", [2]);
        using var page = await visitor.OpenAsync(token);

        page.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ana.LinksAsync()).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task CreateFolder_WhenAStaleLinkNamesThePath_KeepsTheNewFolderPrivate()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        var token = await ana.LinkAsync("Holidays");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        Directory.Delete(Path.Combine(factory.DataDirectory, "files", "homes", ana.UserId.ToString("N"), "Holidays"));
        await ana.CreateFolderAsync("Holidays");
        using var page = await visitor.OpenAsync(token);

        page.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Unlock_WhenTheFormComesFromAnotherSite_Answers403WithoutCountingIt()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:SignInProtection:AddressMaxFailures"] = "1" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf", password: Password);
        using var visitor = PublicLinkTestClient.Visitor(factory, "203.0.113.8");
        using var forged = new HttpRequestMessage(HttpMethod.Post, new Uri($"/s/{token}/unlock", UriKind.Relative))
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("password", "wrong password")]),
        };
        forged.Headers.Add("Origin", "https://attacker.example");

        using var response = await visitor.SendAsync(forged, Token);
        using var unlock = await visitor.UnlockAsync(token, Password);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        unlock.StatusCode.Should().Be(HttpStatusCode.SeeOther);
    }

    [Fact]
    public async Task Unlock_WhenOneLinkFailedTooOftenFromManyAddresses_LocksThatLink()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:PublicLinks:UnlockMaxFailures"] = "2" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf", password: Password);

        foreach (var address in new[] { "198.51.100.1", "198.51.100.2" })
        {
            using var attacker = PublicLinkTestClient.Visitor(factory, address);
            (await attacker.UnlockAsync(token, "wrong password")).Dispose();
        }

        using var visitor = PublicLinkTestClient.Visitor(factory, "198.51.100.3");
        using var response = await visitor.UnlockAsync(token, Password);

        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }


    [Theory]
    [InlineData("same-origin", HttpStatusCode.SeeOther)]
    [InlineData("cross-site", HttpStatusCode.Forbidden)]
    public async Task Unlock_WhenTheBrowserHidesTheOrigin_DecidesOnTheFetchSite(string fetchSite, HttpStatusCode expected)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf", password: Password);
        using var visitor = PublicLinkTestClient.Visitor(factory);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/s/{token}/unlock", UriKind.Relative))
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("password", Password)]),
        };

        // Under Referrer-Policy: no-referrer, browsers send "Origin: null" on form posts, even from the same site.
        request.Headers.Add("Origin", "null");
        request.Headers.Add("Sec-Fetch-Site", fetchSite);
        using var response = await visitor.SendAsync(request, Token);

        response.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task Unlock_WhenManyWrongPasswordsArriveAtOnce_ChecksNoMoreThanTheLinkAllows()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:PublicLinks:UnlockMaxFailures"] = "2" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf", password: Password);
        using var attacker = PublicLinkTestClient.Visitor(factory, "198.51.100.1");

        var answers = await Task.WhenAll(Enumerable.Range(0, 10).Select(async index =>
        {
            using var response = await attacker.UnlockAsync(token, $"wrong {index}");
            return response.StatusCode;
        }));

        answers.Count(status => status == HttpStatusCode.Forbidden).Should().Be(2);
    }
}
