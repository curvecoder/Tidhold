using System.Globalization;
using System.Security.Cryptography;
using Tidhold.SecurityScan.Seeding;

namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>What the <c>dav-fuzz</c> command is given on its command line.</summary>
internal sealed record DavFuzzOptions(Uri Address, string SessionFile, string DataFolder, string ReportFolder, int Seconds, int Seed, int TimeoutSeconds);

/// <summary>
/// The <c>dav-fuzz</c> command: fuzzes WebDAV, CalDAV and CardDAV on the seeded instance, then checks that the instance is
/// still ready and that nothing was written outside the account, and writes <c>dav-fuzz.json</c> for the evaluation.
/// </summary>
internal static class DavFuzzCommand
{
    public const string CanaryFile = "xxe-canary.txt";

    public static async Task<int> RunAsync(DavFuzzOptions options, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var settings = new DavFuzzSettings();
        var origin = options.Address.GetLeftPart(UriPartial.Authority);
        var (canaryToken, canaryUri) = await WriteCanaryAsync(options.ReportFolder, cancellationToken).ConfigureAwait(false);
        var session = await ScanSession.ReadAsync(options.SessionFile, cancellationToken).ConfigureAwait(false);
        using var handler = new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false };
        // Each request has its own timeout, so that a hang is told apart from the end of the run.
        using var client = new HttpClient(handler) { BaseAddress = options.Address, Timeout = Timeout.InfiniteTimeSpan };
        var watch = DataFolderWatch.Start(options.DataFolder, settings);
        DavFuzzPreparation preparation;
        try
        {
            preparation = await new DavFuzzSetup(client).PrepareAsync(session, origin, canaryUri, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is SeedingException or HttpRequestException)
        {
            await error.WriteLineAsync($"The test instance at {origin} could not be prepared for the WebDAV fuzzing: {exception.Message}").ConfigureAwait(false);
            return 1;
        }

        var plan = new DavFuzzPlan(options.Seed, TimeSpan.FromSeconds(options.Seconds), TimeSpan.FromSeconds(options.TimeoutSeconds), canaryToken);
        await output.WriteLineAsync($"Fuzzing WebDAV, CalDAV and CardDAV for {options.Seconds} seconds with seed {options.Seed}.").ConfigureAwait(false);
        var run = await new DavFuzzer(client, settings, TimeProvider.System).RunAsync(preparation, plan, cancellationToken).ConfigureAwait(false);
        var log = new DavFindingLog();
        foreach (var problem in watch.FindProblems())
        {
            log.RecordRunProblem(DavFindingKind.OutOfBounds, problem);
        }

        run = run with { Findings = [.. run.Findings, .. log.Findings] };
        await DavFuzzReport.WriteAsync(options.ReportFolder, origin, run, cancellationToken).ConfigureAwait(false);
        await output.WriteLineAsync(Summary(run)).ConfigureAwait(false);
        return 0;
    }

    /// <summary>Reads the options, or returns null when one is missing or not a number.</summary>
    public static DavFuzzOptions? ReadOptions(string url, string session, string data, string output, string seconds, string seed, string timeout)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address)
            || !int.TryParse(seconds, NumberStyles.None, CultureInfo.InvariantCulture, out var duration) || duration < 1
            || !int.TryParse(seed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var start)
            || !int.TryParse(timeout, NumberStyles.None, CultureInfo.InvariantCulture, out var limit) || limit < 1)
        {
            return null;
        }

        return new DavFuzzOptions(address, session, data, output, duration, start, limit);
    }

    // The token is random for each run and written nowhere else: an answer that holds it read the file through an entity.
    private static async Task<(string Token, string Uri)> WriteCanaryAsync(string reportFolder, CancellationToken cancellationToken)
    {
        var folder = Directory.CreateDirectory(Path.Combine(reportFolder, DavFuzzReport.ReplayFolder)).FullName;
        var token = "davcanary" + RandomNumberGenerator.GetHexString(32, lowercase: true);
        var file = Path.Combine(folder, CanaryFile);
        await File.WriteAllTextAsync(file, token, cancellationToken).ConfigureAwait(false);
        return (token, new Uri(file).AbsoluteUri);
    }

    private static string Summary(DavFuzzRun run)
    {
        var statuses = string.Join(", ", run.Statuses.OrderBy(entry => entry.Key).Select(entry => string.Create(CultureInfo.InvariantCulture, $"{entry.Key}: {entry.Value}")));
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Sent {run.Requests} requests (seed {run.Seed}). Answers: {statuses}. No answer: {run.Unanswered}. Findings: {run.Findings.Count}, written to {DavFuzzReport.FileName}.");
    }
}
