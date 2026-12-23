using System.Net;
using System.Text.Json;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary><c>GET /api/v1/status</c>, read by monitoring such as Home Assistant with a monitoring token (ADR 0041).</summary>
public sealed class ServerStatusTests
{
    private const string StatusPath = "/api/v1/status";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Get_WithAMonitoringToken_ReportsVersionHealthDisksAccountsAndAlerts()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var (_, secret) = await administrator.CreateTokenAsync(["status:read"]);
        using var client = factory.BearerClient(secret);

        using var response = await client.GetPathAsync(StatusPath);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Token));
        var status = await response.ReadJsonAsync(Token);
        status.GetProperty("version").GetString().Should().NotBeNullOrEmpty();
        status.GetProperty("status").GetString().Should().BeOneOf("Healthy", "Degraded", "Unhealthy");
        status.GetProperty("uptimeSeconds").GetInt64().Should().BeGreaterThanOrEqualTo(0);
        status.GetProperty("checks").EnumerateArray().Select(check => check.GetProperty("name").GetString()).Should().Contain("database");
        var disk = status.GetProperty("dataDisk");
        disk.GetProperty("reachable").GetBoolean().Should().BeTrue();
        disk.GetProperty("freeBytes").GetInt64().Should().BePositive();
        disk.GetProperty("usedBytes").GetInt64().Should().BePositive();
        status.GetProperty("storageLocations").ValueKind.Should().Be(JsonValueKind.Array);
        status.GetProperty("accounts").GetProperty("people").GetInt32().Should().Be(2);
        status.GetProperty("alerts").ValueKind.Should().Be(JsonValueKind.Array);
    }

    [Fact]
    public async Task Get_WhenABackupHasRun_ReportsItsTimeAndResultWithoutTheDestination()
    {
        using var factory = new TidholdServerFactory();
        await File.WriteAllTextAsync(
            Path.Combine(factory.DataDirectory, "backup-status.json"),
            """{"finishedAt":"2026-12-23T03:41:00Z","result":"succeeded","copy":"20261223-033000","destination":"/mnt/backup/tidhold","sizeBytes":2048,"copiedBytes":10,"lastSuccessAt":"2026-12-23T03:41:00Z"}""",
            Token);
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (_, secret) = await administrator.CreateTokenAsync(["status:read"]);
        using var client = factory.BearerClient(secret);

        using var response = await client.GetPathAsync(StatusPath);
        var text = await response.Content.ReadAsStringAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK, text);
        var backup = JsonDocument.Parse(text).RootElement.GetProperty("backup");
        backup.GetProperty("result").GetString().Should().Be("succeeded");
        backup.GetProperty("finishedAt").GetDateTimeOffset().Should().Be(new DateTimeOffset(2026, 12, 23, 3, 41, 0, TimeSpan.Zero));
        backup.GetProperty("lastSuccessAt").GetDateTimeOffset().Should().Be(new DateTimeOffset(2026, 12, 23, 3, 41, 0, TimeSpan.Zero));
        backup.GetProperty("sizeBytes").GetInt64().Should().Be(2048);
        text.Should().NotContain("/mnt/backup");
    }

    [Fact]
    public async Task Get_WhenTheLastBackupFailed_KeepsItsProblemAndPathsOutOfTheStatus()
    {
        using var factory = new TidholdServerFactory();
        await File.WriteAllTextAsync(
            Path.Combine(factory.DataDirectory, "backup-status.json"),
            """{"finishedAt":"2026-12-23T03:41:00Z","result":"check-failed","copy":"20261223-033000","destination":"/mnt/backup/tidhold","sizeBytes":2048,"copiedBytes":10,"lastSuccessAt":"2026-12-22T03:41:00Z","problem":"medical-report.pdf differs from its source.","problems":1}""",
            Token);
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (_, secret) = await administrator.CreateTokenAsync(["status:read"]);
        using var client = factory.BearerClient(secret);

        using var response = await client.GetPathAsync(StatusPath);
        var text = await response.Content.ReadAsStringAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK, text);
        JsonDocument.Parse(text).RootElement.GetProperty("backup").GetProperty("result").GetString().Should().Be("check-failed");
        text.Should().NotContain("medical-report").And.NotContain("/mnt/backup");
    }

    [Fact]
    public async Task Get_WhenNoBackupHasRun_ReportsNoBackup()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (_, secret) = await administrator.CreateTokenAsync(["status:read"]);
        using var client = factory.BearerClient(secret);

        using var response = await client.GetPathAsync(StatusPath);
        var status = await response.ReadJsonAsync(Token);

        status.GetProperty("backup").ValueKind.Should().Be(JsonValueKind.Null);
        status.GetProperty("checks").EnumerateArray().Select(check => check.GetProperty("name").GetString()).Should().Contain("backup");
    }

    [Fact]
    public async Task Get_WithTheSessionOfAPerson_IsForbidden()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        using var response = await ana.Api.Client.GetAsync(new Uri("/api/status", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Get_FromOutsideTheAdministrationNetworks_IsForbidden()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Administration:AllowedNetworks:0"] = "10.0.0.0/8",
        });
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (_, secret) = await administrator.CreateTokenAsync(["status:read"]);
        using var client = factory.BearerClient(secret, "203.0.113.9");

        using var response = await client.GetPathAsync(StatusPath);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Get_WithAFilesToken_IsForbidden()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (_, secret) = await administrator.CreateTokenAsync(["files:read"]);
        using var client = factory.BearerClient(secret);

        using var response = await client.GetPathAsync(StatusPath);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
