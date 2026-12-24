using System.Text;
using AwesomeAssertions;
using Tidhold.SecurityScan.DavFuzzing;
using Tidhold.SecurityScan.Evaluation;

namespace Tidhold.SecurityScan.Tests;

public sealed class DavFuzzReportTests : IDisposable
{
    private readonly DirectoryInfo _reports = Directory.CreateTempSubdirectory("tidhold-dav-fuzz-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WriteAsync_WhenTheRunHasFindings_WritesAReportTheEvaluationReads()
    {
        var run = Run(new DavFinding(DavFindingKind.ServerError, "REPORT", 500, "/dav-calendars/{collection}/", Request(), 3, string.Empty));

        await DavFuzzReport.WriteAsync(_reports.FullName, "https://localhost:5001", run, Token);
        var (findings, read, _) = await ReportFolder.ReadAsync(_reports.FullName, Token);

        read.Should().Contain(DavFuzzReport.FileName);
        findings.Should().ContainSingle().Which.Should().Match<Finding>(finding =>
            finding.Tool == "dav-fuzz" && finding.Id == "dav-500" && finding.Risk == Risk.High
            && finding.Location.Contains("REPORT /dav-calendars/{collection}/", StringComparison.Ordinal)
            && finding.Location.Contains("dav-fuzz/dav-500-001.http", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WriteAsync_WhenAFindingHasARequest_WritesItsReplayFileAndBody()
    {
        var run = Run(new DavFinding(DavFindingKind.ServerError, "REPORT", 500, "/dav-calendars/{collection}/", Request(), 1, string.Empty));

        await DavFuzzReport.WriteAsync(_reports.FullName, "https://localhost:5001", run, Token);

        var folder = Path.Combine(_reports.FullName, DavFuzzReport.ReplayFolder);
        (await File.ReadAllTextAsync(Path.Combine(folder, "dav-500-001.http"), Token)).Should().Contain("REPORT {{origin}}/dav-calendars/abc/");
        (await File.ReadAllTextAsync(Path.Combine(folder, "dav-500-001.body"), Token)).Should().Be("<x/>");
    }

    [Fact]
    public async Task WriteAsync_WhenTheRunEnded_RecordsTheSeedAndTheRequestCount()
    {
        var run = Run();

        await DavFuzzReport.WriteAsync(_reports.FullName, "https://localhost:5001", run, Token);

        var json = await File.ReadAllTextAsync(Path.Combine(_reports.FullName, DavFuzzReport.FileName), Token);
        json.Should().Contain("\"seed\": 42").And.Contain("\"requests\": 120");
    }

    public void Dispose() => _reports.Delete(recursive: true);

    private static DavFuzzRun Run(params DavFinding[] findings) =>
        new(42, 300, 120, new Dictionary<int, int> { [207] = 100, [500] = 3 }, 0, findings);

    private static DavRequest Request() =>
        new(5, "REPORT", "/dav-calendars/abc/", "/dav-calendars/{collection}/", [new DavHeader("Depth", "1")], Encoding.UTF8.GetBytes("<x/>"), DavCredential.Calendars, string.Empty, ExceedsLimit: false);
}
