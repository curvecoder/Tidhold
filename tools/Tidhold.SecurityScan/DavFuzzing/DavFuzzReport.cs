using System.Globalization;
using System.Text.Json;

namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>What a run did: the request count by status, and its findings.</summary>
/// <param name="Unanswered">Requests that got no answer: timeouts and lost connections, expected ones included.</param>
internal sealed record DavFuzzRun(int Seed, int Seconds, int Requests, IReadOnlyDictionary<int, int> Statuses, int Unanswered, IReadOnlyList<DavFinding> Findings);

/// <summary>Writes <c>dav-fuzz.json</c>, read by the evaluation, and a replayable request for each finding under <c>dav-fuzz/</c>.</summary>
internal static class DavFuzzReport
{
    public const string FileName = "dav-fuzz.json";
    public const string ReplayFolder = "dav-fuzz";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static async Task WriteAsync(string folder, string origin, DavFuzzRun run, CancellationToken cancellationToken)
    {
        var replays = Directory.CreateDirectory(Path.Combine(folder, ReplayFolder)).FullName;
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        var findings = new List<ReportFinding>();
        foreach (var finding in run.Findings)
        {
            var number = numbers[finding.Kind.Id] = numbers.GetValueOrDefault(finding.Kind.Id) + 1;
            var replay = finding.FirstRequest is { } request
                ? await WriteReplayAsync(replays, origin, finding, request, number, cancellationToken).ConfigureAwait(false)
                : string.Empty;
            findings.Add(new ReportFinding(
                finding.Kind.Id, finding.Kind.Name, finding.Kind.Risk.ToString(), finding.Method, finding.Status, finding.Route, finding.Count, replay, finding.Detail));
        }

        var statuses = run.Statuses.OrderBy(entry => entry.Key).ToDictionary(entry => entry.Key.ToString(CultureInfo.InvariantCulture), entry => entry.Value, StringComparer.Ordinal);
        var report = new ReportFile(run.Seed, run.Seconds, run.Requests, run.Unanswered, statuses, findings);
        await File.WriteAllTextAsync(Path.Combine(folder, FileName), JsonSerializer.Serialize(report, Json), cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string> WriteReplayAsync(string folder, string origin, DavFinding finding, DavRequest request, int number, CancellationToken cancellationToken)
    {
        var name = string.Create(CultureInfo.InvariantCulture, $"{finding.Kind.Id}-{number:000}");
        string? bodyFile = null;
        if (!request.Body.IsEmpty)
        {
            bodyFile = name + ".body";
            await File.WriteAllBytesAsync(Path.Combine(folder, bodyFile), request.Body, cancellationToken).ConfigureAwait(false);
        }

        var title = string.Create(CultureInfo.InvariantCulture, $"{finding.Kind.Id} ({finding.Kind.Name}), raised by {finding.Count} request(s)");
        await File.WriteAllTextAsync(Path.Combine(folder, name + ".http"), DavReplayFile.Format(request, origin, title, bodyFile), cancellationToken).ConfigureAwait(false);
        return $"{ReplayFolder}/{name}.http";
    }

    private sealed record ReportFile(int Seed, int Seconds, int Requests, int Unanswered, IReadOnlyDictionary<string, int> Statuses, IReadOnlyList<ReportFinding> Findings);

    private sealed record ReportFinding(string Id, string Name, string Risk, string Method, int? Status, string Route, int Count, string Replay, string Detail);
}
