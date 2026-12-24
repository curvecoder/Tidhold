using System.Text.Json;

namespace Tidhold.SecurityScan.Evaluation;

/// <summary>The reports scripts/Test-Security.ps1 leaves in its report folder, and the accepted findings file.</summary>
internal static class ReportFolder
{
    private static readonly (string File, Func<string, IReadOnlyList<Finding>> Read)[] Reports =
    [
        ("zap-api.json", ScannerReport.ReadZap),
        ("zap-baseline.json", ScannerReport.ReadZap),
        ("zap-public.json", ScannerReport.ReadZap),
        ("nuclei.jsonl", text => ScannerReport.ReadNuclei(text.Split('\n'))),
        ("testssl.json", ScannerReport.ReadTestssl),
        ("schemathesis.xml", ScannerReport.ReadSchemathesis),
        (DavFuzzing.DavFuzzReport.FileName, ScannerReport.ReadDavFuzz),
    ];

    public static async Task<(IReadOnlyList<Finding> Findings, IReadOnlyList<string> Read, IReadOnlyList<string> Missing)> ReadAsync(
        string folder,
        CancellationToken cancellationToken)
    {
        var findings = new List<Finding>();
        var read = new List<string>();
        var missing = new List<string>();
        foreach (var (file, parse) in Reports)
        {
            var path = Path.Combine(folder, file);
            if (!File.Exists(path))
            {
                missing.Add(file);
                continue;
            }

            findings.AddRange(parse(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false)));
            read.Add(file);
        }

        return (findings, read, missing);
    }

    public static async Task<IReadOnlyList<AcceptedFinding>> ReadAcceptedAsync(string path, CancellationToken cancellationToken)
    {
        var stream = File.OpenRead(path);
        await using (stream.ConfigureAwait(false))
        {
            var file = await JsonSerializer.DeserializeAsync<AcceptedFindingsFile>(stream, JsonSerializerOptions.Web, cancellationToken).ConfigureAwait(false);
            return file?.Accepted ?? [];
        }
    }

    private sealed record AcceptedFindingsFile(IReadOnlyList<AcceptedFinding> Accepted);
}
