using AwesomeAssertions;

namespace Tidhold.SecurityScan.Tests;

public sealed class ScanCommandLineTests : IDisposable
{
    private readonly DirectoryInfo _reports = Directory.CreateTempSubdirectory("tidhold-scan-");

    [Fact]
    public async Task Evaluate_WhenAReportHoldsAnUnacceptedHighFinding_ReturnsOneAndWritesTheSummary()
    {
        await File.WriteAllTextAsync(Path.Combine(_reports.FullName, "nuclei.jsonl"),
            """{"template-id":"exposed-sqlite","info":{"name":"Exposed SQLite file","severity":"high"},"matched-at":"https://x/tidhold.db"}""",
            TestContext.Current.CancellationToken);
        var accepted = await WriteAcceptedAsync("""{"accepted":[]}""");
        using var output = new StringWriter();

        var exitCode = await RunEvaluateAsync(accepted, "medium", output);

        exitCode.Should().Be(1);
        output.ToString().Should().Contain("exposed-sqlite");
        (await File.ReadAllTextAsync(Path.Combine(_reports.FullName, "summary.md"), TestContext.Current.CancellationToken)).Should().Contain("Exposed SQLite file");
    }

    [Fact]
    public async Task Evaluate_WhenTheOnlyFindingIsAccepted_ReturnsZero()
    {
        await File.WriteAllTextAsync(Path.Combine(_reports.FullName, "nuclei.jsonl"),
            """{"template-id":"exposed-sqlite","info":{"name":"Exposed SQLite file","severity":"high"},"matched-at":"https://x/tidhold.db"}""",
            TestContext.Current.CancellationToken);
        var accepted = await WriteAcceptedAsync("""{"accepted":[{"tool":"nuclei","id":"exposed-sqlite","reason":"A test fixture"}]}""");
        using var output = new StringWriter();

        var exitCode = await RunEvaluateAsync(accepted, "medium", output);

        exitCode.Should().Be(0);
        output.ToString().Should().Contain("A test fixture");
    }

    [Fact]
    public async Task Evaluate_WhenNoReportWasWritten_ReturnsThreeAndSaysNothingWasScanned()
    {
        var accepted = await WriteAcceptedAsync("""{"accepted":[]}""");
        using var output = new StringWriter();

        var exitCode = await RunEvaluateAsync(accepted, "medium", output);

        exitCode.Should().Be(3);
        output.ToString().Should().Contain("NOT RUN").And.NotContain("PASSED");
    }

    [Fact]
    public async Task Evaluate_WhenAnExpectedReportIsMissing_ReturnsOneAndNamesIt()
    {
        await File.WriteAllTextAsync(Path.Combine(_reports.FullName, "nuclei.jsonl"), string.Empty, TestContext.Current.CancellationToken);
        var accepted = await WriteAcceptedAsync("""{"accepted":[]}""");
        using var output = new StringWriter();

        var exitCode = await ScanCommandLine.RunAsync(
            ["evaluate", "--reports", _reports.FullName, "--accepted", accepted, "--fail-on", "medium", "--expected", "zap-api.json,nuclei.jsonl"],
            output,
            TextWriter.Null,
            TestContext.Current.CancellationToken);

        exitCode.Should().Be(1, "a scanner that wrote no report scanned nothing, which must not pass");
        output.ToString().Should().Contain("INCOMPLETE").And.Contain("zap-api.json").And.NotContain("PASSED");
    }

    [Fact]
    public async Task Run_WhenTheCommandIsUnknown_PrintsTheUsageAndReturnsTwo()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await ScanCommandLine.RunAsync(["scan-everything"], output, error, TestContext.Current.CancellationToken);

        exitCode.Should().Be(2);
        error.ToString().Should().Contain("evaluate --reports");
    }

    [Fact]
    public async Task Run_WhenDavFuzzHasNoSeed_PrintsItsUsageAndReturnsTwo()
    {
        using var error = new StringWriter();

        var exitCode = await ScanCommandLine.RunAsync(
            ["dav-fuzz", "--url", "https://localhost:5001", "--session", "session.json", "--data", "data", "--output", _reports.FullName, "--seconds", "10", "--timeout", "30"],
            TextWriter.Null,
            error,
            TestContext.Current.CancellationToken);

        exitCode.Should().Be(2);
        error.ToString().Should().Contain("dav-fuzz --url");
    }

    public void Dispose() => _reports.Delete(recursive: true);

    private async Task<string> WriteAcceptedAsync(string content)
    {
        var path = Path.Combine(_reports.FullName, "accepted.json");
        await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken);
        return path;
    }

    private Task<int> RunEvaluateAsync(string accepted, string failOn, StringWriter output) =>
        ScanCommandLine.RunAsync(
            ["evaluate", "--reports", _reports.FullName, "--accepted", accepted, "--fail-on", failOn],
            output,
            TextWriter.Null,
            TestContext.Current.CancellationToken);
}
