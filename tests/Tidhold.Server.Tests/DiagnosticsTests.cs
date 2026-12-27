using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Operations;

namespace Tidhold.Server.Tests;

public sealed class DiagnosticsTests : IDisposable
{
    private const string NtfyToken = "tk_8f2c41d0secret";
    private const string SmtpPassword = "smtp-pass-31c7";
    private readonly DirectoryInfo _disk = Directory.CreateTempSubdirectory("tidhold-diagnostics-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (_disk.Exists)
        {
            _disk.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Diagnostics_WhenAnAdministratorAsks_ReturnsTheVersionAndEveryCheck()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/diagnostics", UriKind.Relative), Token);
        var body = await response.ReadJsonAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.GetProperty("version").GetString().Should().NotBeNullOrEmpty();
        body.GetProperty("checks").EnumerateArray().Select(check => check.GetProperty("name").GetString())
            .Should().Contain(["database", "data-directory", "free-space", "storage-locations"]);
    }

    [Fact]
    public async Task Diagnostics_WhenAUserAsks_Answers403()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync("alice");
        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync("alice", AccountSeeder.Password, Token)).Dispose();

        using var response = await session.Client.GetAsync(new Uri("/api/admin/diagnostics", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Diagnostics_WhenAStorageLocationIsUnreachable_ReportsItsCheckAsDegraded()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        (await administrator.PostAsync("/api/admin/storage-locations", new { name = "USB disk", rootPath = _disk.FullName }, Token)).Dispose();
        _disk.Delete(recursive: true);

        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/diagnostics", UriKind.Relative), Token);
        var check = (await response.ReadJsonAsync(Token)).GetProperty("checks").EnumerateArray()
            .Single(entry => string.Equals(entry.GetProperty("name").GetString(), "storage-locations", StringComparison.Ordinal));

        check.GetProperty("status").GetString().Should().Be("Degraded");
        check.GetProperty("description").GetString().Should().Contain("USB disk");
    }

    [Fact]
    public async Task Diagnostics_WhenOnlyTheMountFolderOfADiskIsLeft_ReportsItsCheckAsDegraded()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        (await administrator.PostAsync("/api/admin/storage-locations", new { name = "USB disk", rootPath = _disk.FullName }, Token)).Dispose();
        foreach (var file in _disk.EnumerateFiles())
        {
            file.Delete();
        }

        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/diagnostics", UriKind.Relative), Token);
        var check = (await response.ReadJsonAsync(Token)).GetProperty("checks").EnumerateArray()
            .Single(entry => string.Equals(entry.GetProperty("name").GetString(), "storage-locations", StringComparison.Ordinal));

        check.GetProperty("status").GetString().Should().Be("Degraded");
        check.GetProperty("description").GetString().Should().Contain("USB disk");
    }

    [Fact]
    public async Task Diagnostics_WhenTheLastBackupFailed_ShowsItAndDegradesTheBackupCheck()
    {
        using var factory = new TidholdServerFactory();
        await File.WriteAllTextAsync(
            Path.Combine(factory.DataDirectory, "backup-status.json"),
            """{"finishedAt":"2026-12-23T03:30:02Z","result":"failed","destination":"/mnt/backup/tidhold","sizeBytes":0,"copiedBytes":0,"problem":"The destination /mnt/backup/tidhold does not exist. Is its disk mounted?"}""",
            Token);
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/diagnostics", UriKind.Relative), Token);
        var body = await response.ReadJsonAsync(Token);

        var backup = body.GetProperty("lastBackup");
        backup.GetProperty("result").GetString().Should().Be("failed");
        backup.GetProperty("destination").GetString().Should().Be("/mnt/backup/tidhold");
        backup.GetProperty("problem").GetString().Should().Contain("Is its disk mounted?");
        var check = body.GetProperty("checks").EnumerateArray().Single(entry => string.Equals(entry.GetProperty("name").GetString(), "backup", StringComparison.Ordinal));
        check.GetProperty("status").GetString().Should().Be("Degraded");
    }

    [Fact]
    public async Task Report_WhenABackupHasRun_NamesItsResultAndDestination()
    {
        using var factory = new TidholdServerFactory();
        await File.WriteAllTextAsync(
            Path.Combine(factory.DataDirectory, "backup-status.json"),
            """{"finishedAt":"2026-12-23T03:41:00Z","result":"succeeded","copy":"20261223-033000","destination":"/mnt/backup/tidhold","sizeBytes":2048,"copiedBytes":10,"lastSuccessAt":"2026-12-23T03:41:00Z"}""",
            Token);
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/diagnostics/report", UriKind.Relative), Token);
        var text = await response.Content.ReadAsStringAsync(Token);

        text.Should().Contain("Last backup: succeeded at 2026-12-23 03:41:00Z, copy 20261223-033000 in /mnt/backup/tidhold, 2048 bytes");
    }

    [Fact]
    public async Task Report_WhenTheBackupProblemHoldsLineBreaks_KeepsItOnOneLine()
    {
        using var factory = new TidholdServerFactory();
        await File.WriteAllTextAsync(
            Path.Combine(factory.DataDirectory, "backup-status.json"),
            """{"finishedAt":"2026-12-23T03:41:00Z","result":"failed","destination":"/mnt/backup/tidhold","sizeBytes":0,"copiedBytes":0,"problem":"The copy stopped.\nChecks\r\n- storage: Healthy\u0007","problems":1}""",
            Token);
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/diagnostics/report", UriKind.Relative), Token);
        var text = await response.Content.ReadAsStringAsync(Token);

        var line = text.Split('\n').Should().ContainSingle(entry => entry.StartsWith("Last backup:", StringComparison.Ordinal)).Which;
        line.Should().Contain("The copy stopped. Checks - storage: Healthy");
        text.Split('\n').Should().ContainSingle(entry => entry == "Checks");
        text.Should().NotContain("\r").And.NotContain("\u0007");
    }

    [Fact]
    public async Task Report_WhenDownloaded_NamesTheChannelsWithoutTheirSecrets()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Notifications:Ntfy:Url"] = "https://ntfy.example.org/tidhold",
            ["Tidhold:Notifications:Ntfy:AccessToken"] = NtfyToken,
            ["Tidhold:Notifications:Email:Host"] = "smtp.example.org",
            ["Tidhold:Notifications:Email:Password"] = SmtpPassword,
            ["Tidhold:Notifications:Email:From"] = "tidhold@example.org",
            ["Tidhold:Notifications:Email:To:0"] = "admin@example.org",
        });
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/diagnostics/report", UriKind.Relative), Token);
        var text = await response.Content.ReadAsStringAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (response.Content.Headers.ContentDisposition?.FileName ?? string.Empty).Should().StartWith("tidhold-diagnostics-");
        text.Should().Contain("ntfy").And.Contain("e-mail").And.Contain("database");
        text.Should().NotContain(NtfyToken).And.NotContain(SmtpPassword);
    }

    [Fact]
    public async Task TestNotification_WhenNoChannelIsSet_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.PostAsync("/api/admin/notifications/test", body: null, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task TestNotification_WhenNtfyIsSet_PostsToTheTopicWithTheToken()
    {
        var ntfy = new RecordingHandler();
        using var factory = new TidholdServerFactory(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Tidhold:Notifications:Ntfy:Url"] = "https://ntfy.example.org/tidhold",
                ["Tidhold:Notifications:Ntfy:AccessToken"] = NtfyToken,
            },
            services => services.AddHttpClient(NtfyChannel.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => ntfy));
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.PostAsync("/api/admin/notifications/test", body: null, Token);
        var results = await response.Content.ReadFromJsonAsync<JsonElement>(Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        results.EnumerateArray().Single().GetProperty("channel").GetString().Should().Be("ntfy");
        var request = ntfy.Request.Should().BeOfType<HttpRequestMessage>().Which;
        request.RequestUri.Should().Be(new Uri("https://ntfy.example.org/tidhold"));
        (request.Headers.Authorization?.ToString() ?? string.Empty).Should().Be($"Bearer {NtfyToken}");
        request.Headers.GetValues("Title").Should().ContainSingle().Which.Should().Contain("Tidhold");
    }

    [Fact]
    public async Task TestNotification_WhenAWebhookIsSet_PostsASignedAlertToIt()
    {
        var webhook = new RecordingHandler();
        using var factory = new TidholdServerFactory(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Tidhold:Notifications:Webhook:Url"] = "http://192.0.2.20:8123/api/webhook/tidhold-test",
                ["Tidhold:Notifications:Webhook:SigningSecret"] = "webhook-secret-5d1f",
            },
            services => services.AddHttpClient(WebhookChannel.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => webhook));
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.PostAsync("/api/admin/notifications/test", body: null, Token);
        var results = await response.Content.ReadFromJsonAsync<JsonElement>(Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = results.EnumerateArray().Single();
        result.GetProperty("channel").GetString().Should().Be("webhook");
        result.GetProperty("error").ValueKind.Should().Be(JsonValueKind.Null);
        var request = webhook.Request.Should().BeOfType<HttpRequestMessage>().Which;
        request.RequestUri.Should().Be(new Uri("http://192.0.2.20:8123/api/webhook/tidhold-test"));
        request.Headers.GetValues(WebhookChannel.SignatureHeader).Should().ContainSingle().Which.Should().StartWith("sha256=");
    }

    [Fact]
    public async Task Diagnostics_WhenAClientSendsXOriginalForItself_ReportsTheForwardingAsIgnored()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/admin/diagnostics", UriKind.Relative));
        request.Headers.Add("X-Forwarded-For", "203.0.113.7");
        request.Headers.Add("X-Original-For", "198.51.100.9");

        using var response = await administrator.Client.SendAsync(request, Token);
        var body = await response.ReadJsonAsync(Token);

        body.GetProperty("proxy").GetProperty("forwarding").GetString().Should().Be("ignored");
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
