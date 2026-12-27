using System.Globalization;
using System.Text.Json;
using Tidhold.SecurityScan.DavFuzzing;
using Tidhold.SecurityScan.Evaluation;
using Tidhold.SecurityScan.Seeding;

namespace Tidhold.SecurityScan;

/// <summary>
/// The commands of the tool: <c>seed</c> a test instance, <c>dav-fuzz</c> its WebDAV, CalDAV and CardDAV routes, <c>check</c>
/// that the scans stayed in bounds, <c>evaluate</c> the scanner reports (ADR 0014).
/// </summary>
internal static class ScanCommandLine
{
    /// <summary>The exit code when no report was found: a skipped scan must never read as a passed one.</summary>
    public const int NothingScanned = 3;

    public const string Usage = """
        Usage:
          Tidhold.SecurityScan seed --url <https://localhost:port> --data <data folder> --output <folder> --timeout <seconds> [--excluded <routes file>]
          Tidhold.SecurityScan dav-fuzz --url <https://localhost:port> --session <session.json> --data <data folder> --output <folder> --seconds <n> --seed <int> --timeout <seconds>
          Tidhold.SecurityScan check --url <https://localhost:port> --session <session.json> --data <data folder> --timeout <seconds>
          Tidhold.SecurityScan evaluate --reports <folder> --accepted <file> --fail-on <info|low|medium|high|critical> [--expected <report,report>]
        """;

    public static async Task<int> RunAsync(IReadOnlyList<string> args, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var options = ReadOptions(args.Skip(1).ToList());
        var command = args.Count == 0 || options is null ? string.Empty : args[0];
        return command switch
        {
            "seed" when HasAll(options, "url", "data", "output", "timeout") => await SeedAsync(Value(options, "url"), Value(options, "data"), Value(options, "output"), Value(options, "timeout"), Value(options, "excluded"), output, error, cancellationToken).ConfigureAwait(false),
            "dav-fuzz" when HasAll(options, "url", "session", "data", "output", "seconds", "seed", "timeout") => await DavFuzzAsync(options, output, error, cancellationToken).ConfigureAwait(false),
            "check" when HasAll(options, "url", "session", "data", "timeout") => await CheckAsync(Value(options, "url"), Value(options, "session"), Value(options, "data"), Value(options, "timeout"), output, error, cancellationToken).ConfigureAwait(false),
            "evaluate" when HasAll(options, "reports", "accepted", "fail-on") => await EvaluateAsync(Value(options, "reports"), Value(options, "accepted"), Value(options, "fail-on"), Value(options, "expected"), output, error, cancellationToken).ConfigureAwait(false),
            _ => await UsageAsync(error).ConfigureAwait(false),
        };
    }

    private static async Task<int> SeedAsync(string url, string data, string folder, string timeout, string excludedFile, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || !int.TryParse(timeout, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds < 1)
        {
            return await UsageAsync(error).ConfigureAwait(false);
        }

        var setupCode = (await File.ReadAllTextAsync(Path.Combine(data, "setup-code"), cancellationToken).ConfigureAwait(false)).Trim();
        using var handler = new HttpClientHandler { UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = address, Timeout = TimeSpan.FromSeconds(seconds) };
        try
        {
            var session = await new InstanceSeeder(client, TimeProvider.System).SeedAsync(setupCode, cancellationToken).ConfigureAwait(false);
            var excluded = await ExcludedRoutes.ReadAsync(excludedFile, cancellationToken).ConfigureAwait(false);
            await (session with { ApiDocument = ApiDocumentScope.Without(session.ApiDocument, excluded) }).WriteAsync(folder, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is SeedingException or HttpRequestException)
        {
            await error.WriteLineAsync($"The test instance at {url} could not be seeded: {exception.Message}").ConfigureAwait(false);
            return 1;
        }

        await output.WriteLineAsync($"Seeded {url}; session and API document written to {folder}.").ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> DavFuzzAsync(Dictionary<string, string>? options, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var read = DavFuzzCommand.ReadOptions(
            Value(options, "url"), Value(options, "session"), Value(options, "data"), Value(options, "output"), Value(options, "seconds"), Value(options, "seed"), Value(options, "timeout"));
        return read is null
            ? await UsageAsync(error).ConfigureAwait(false)
            : await DavFuzzCommand.RunAsync(read, output, error, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> CheckAsync(string url, string sessionFile, string data, string timeout, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || !int.TryParse(timeout, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds < 1)
        {
            return await UsageAsync(error).ConfigureAwait(false);
        }

        using var sessionDocument = JsonDocument.Parse(await File.ReadAllTextAsync(sessionFile, cancellationToken).ConfigureAwait(false));
        var cookieHeader = sessionDocument.RootElement.GetProperty("cookieHeader").GetString() ?? string.Empty;
        using var handler = new HttpClientHandler { UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = address, Timeout = TimeSpan.FromSeconds(seconds) };
        string? problem;
        try
        {
            problem = await new ScanBoundsCheck(client).FindProblemAsync(cookieHeader, data, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            problem = $"The test instance at {url} did not answer the check: {exception.Message}";
        }

        if (problem is not null)
        {
            await error.WriteLineAsync(problem).ConfigureAwait(false);
            return 1;
        }

        await output.WriteLineAsync("The administrator session still works and every storage location is inside the data folder.").ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> EvaluateAsync(string folder, string acceptedFile, string failOnName, string expected, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<Risk>(failOnName, ignoreCase: true, out var failOn) || !Enum.IsDefined(failOn))
        {
            return await UsageAsync(error).ConfigureAwait(false);
        }

        var (findings, read, missing) = await ReportFolder.ReadAsync(folder, cancellationToken).ConfigureAwait(false);
        var accepted = await ReportFolder.ReadAcceptedAsync(acceptedFile, cancellationToken).ConfigureAwait(false);
        var result = FindingEvaluation.Evaluate(findings, accepted, failOn);
        // A scanner that ran but wrote no report scanned nothing. The calling script names the reports its scanners must write.
        var absent = expected.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(name => !read.Contains(name, StringComparer.Ordinal)).ToList();
        var summary = ScanSummary.Format(result, read, missing, failOn, absent);
        await File.WriteAllTextAsync(Path.Combine(folder, "summary.md"), summary, cancellationToken).ConfigureAwait(false);
        await output.WriteAsync(summary).ConfigureAwait(false);
        if (read.Count == 0 && absent.Count == 0)
        {
            return NothingScanned;
        }

        return result.Passed && absent.Count == 0 ? 0 : 1;
    }

    private static async Task<int> UsageAsync(TextWriter error)
    {
        await error.WriteLineAsync(Usage).ConfigureAwait(false);
        return 2;
    }

    // Options come as "--name value" pairs. Anything else is a mistake in the calling script.
    private static Dictionary<string, string>? ReadOptions(IReadOnlyList<string> words)
    {
        if (words.Count % 2 != 0)
        {
            return null;
        }

        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < words.Count; index += 2)
        {
            if (!words[index].StartsWith("--", StringComparison.Ordinal) || !options.TryAdd(words[index][2..], words[index + 1]))
            {
                return null;
            }
        }

        return options;
    }

    private static bool HasAll(Dictionary<string, string>? options, params string[] names) => options is not null && names.All(options.ContainsKey);

    private static string Value(Dictionary<string, string>? options, string name) => options?.GetValueOrDefault(name) ?? string.Empty;
}
