using System.Net;
using System.Text;
using AwesomeAssertions;
using Tidhold.SecurityScan.DavFuzzing;

namespace Tidhold.SecurityScan.Tests;

public sealed class DavFuzzerTests : IDisposable
{
    private const string Origin = "https://localhost:5001";
    private const string CanaryToken = "canary-5f1e0c2a9b";
    private const string FilesPassword = "files-app-password-secret";
    private const string CalendarsPassword = "calendars-app-password-secret";

    private static readonly DavFuzzSettings Settings = new() { DelayBetweenRequests = TimeSpan.Zero, RequestsBetweenRestores = 50 };

    private readonly DirectoryInfo _reports = Directory.CreateTempSubdirectory("tidhold-dav-fuzzer-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RunAsync_WhenEveryAnswerIs500_ReportsServerErrorsGroupedByMethodAndRoute()
    {
        using var handler = ScriptedHandler.Always(HttpStatusCode.InternalServerError);

        var run = await RunAsync(handler, TimeSpan.FromMilliseconds(500));

        run.Requests.Should().BeGreaterThan(10);
        run.Findings.Should().Contain(finding => finding.Kind == DavFindingKind.ServerError);
        run.Findings.Select(finding => $"{finding.Kind.Id} {finding.Method} {finding.Status} {finding.Route}").Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task RunAsync_WhenAnAnswerHoldsTheCanary_ReportsACriticalExternalEntity()
    {
        using var handler = ScriptedHandler.Always(HttpStatusCode.MultiStatus, $"<d:multistatus>{CanaryToken}</d:multistatus>");

        var run = await RunAsync(handler, TimeSpan.FromMilliseconds(200));

        run.Findings.Should().Contain(finding => finding.Kind == DavFindingKind.ExternalEntity);
    }

    [Fact]
    public async Task RunAsync_WhenNoAnswerComesInTime_ReportsAHang()
    {
        using var handler = new ScriptedHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var run = await RunAsync(handler, TimeSpan.FromMilliseconds(300), requestTimeout: TimeSpan.FromMilliseconds(50));

        run.Findings.Should().Contain(finding => finding.Kind == DavFindingKind.Hang && finding.Status == null);
    }

    [Fact]
    public async Task RunAsync_WhenTheInstanceIsNotReadyAtTheEnd_ReportsIt()
    {
        using var handler = new ScriptedHandler((request, _) => Task.FromResult(new HttpResponseMessage(
            string.Equals(request.RequestUri?.AbsolutePath, "/health/ready", StringComparison.Ordinal) ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.MultiStatus)));

        var run = await RunAsync(handler, TimeSpan.FromMilliseconds(100));

        run.Findings.Should().Contain(finding => finding.Kind == DavFindingKind.NotReady && finding.Detail.Contains("503", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RunAsync_WhenRequestsUseAppPasswords_SendsThemAsBasicCredentials()
    {
        using var handler = ScriptedHandler.Always(HttpStatusCode.MultiStatus);

        await RunAsync(handler, TimeSpan.FromMilliseconds(200));

        var expected = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("scanner:" + FilesPassword));
        handler.Seen.Should().Contain(request => request.Authorization == expected);
    }

    [Fact]
    public async Task WriteAsync_WhenTheRunFoundErrors_WritesNoCredentialInTheReports()
    {
        using var handler = ScriptedHandler.Always(HttpStatusCode.InternalServerError);
        var run = await RunAsync(handler, TimeSpan.FromMilliseconds(500));

        await DavFuzzReport.WriteAsync(_reports.FullName, Origin, run, Token);

        var texts = _reports.EnumerateFiles("*", SearchOption.AllDirectories).Select(file => File.ReadAllText(file.FullName)).ToList();
        texts.Should().HaveCountGreaterThan(1);
        texts.Should().NotContain(text => text.Contains(FilesPassword, StringComparison.Ordinal) || text.Contains(CalendarsPassword, StringComparison.Ordinal)
            || text.Contains(Convert.ToBase64String(Encoding.UTF8.GetBytes("scanner:" + FilesPassword)), StringComparison.Ordinal));
    }

    public void Dispose() => _reports.Delete(recursive: true);

    private static async Task<DavFuzzRun> RunAsync(ScriptedHandler handler, TimeSpan duration, TimeSpan? requestTimeout = null)
    {
        using var client = new HttpClient(handler, disposeHandler: false);
        var targets = new DavTargets(Origin, "scanner", "Documents", "Documents/notes.txt", ["Documents"], "/dav-calendars/0f8fad5bd9cb469fa16570867728950e/",
            "/dav-contacts/7c9e6679742540de944be07fc1f90ae7/", "file:///C:/reports/dav-fuzz/xxe-canary.txt", [], []);
        var preparation = new DavFuzzPreparation(new DavCredentials("scanner", FilesPassword, CalendarsPassword), targets);
        var fuzzer = new DavFuzzer(client, Settings, TimeProvider.System);
        return await fuzzer.RunAsync(preparation, new DavFuzzPlan(Seed: 3, duration, requestTimeout ?? TimeSpan.FromSeconds(5), CanaryToken), Token);
    }
}
