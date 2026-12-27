using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Tidhold.SecurityScan.Evaluation;

/// <summary>
/// Reads the reports of ZAP (JSON), Nuclei (JSON lines), testssl.sh (JSON), Schemathesis (JUnit XML) and the WebDAV fuzzer
/// (JSON) into findings.
/// </summary>
internal static partial class ScannerReport
{
    private const string DeletedResourceCheck = "ST301";
    private const string StatusCodeAlert = "100000";

    public static IReadOnlyList<Finding> ReadZap(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("site").EnumerateArray()
            .SelectMany(site => site.GetProperty("alerts").EnumerateArray())
            .SelectMany(alert =>
            {
                var risk = IsServerError(alert) ? Risk.High : ZapRisk(Text(alert, "riskcode"));
                return ZapLocations(alert.GetProperty("instances"), risk)
                    .Select(location => new Finding("zap", Text(alert, "pluginid"), Text(alert, "alert"), risk, location));
            })
            .ToList();
    }

    // ZAP calls an answer 500 a low risk. It is an error the server did not foresee, and the WebDAV fuzzer calls it high too.
    private static bool IsServerError(JsonElement alert) =>
        string.Equals(Text(alert, "pluginid"), StatusCodeAlert, StringComparison.Ordinal) && Text(alert, "alert").Contains("Server Error", StringComparison.Ordinal);

    public static IReadOnlyList<Finding> ReadNuclei(IEnumerable<string> lines) =>
        lines.Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line =>
            {
                using var document = JsonDocument.Parse(line);
                var result = document.RootElement;
                var info = result.GetProperty("info");
                return new Finding("nuclei", Text(result, "template-id"), Text(info, "name"), NamedRisk(Text(info, "severity")), Text(result, "matched-at"));
            })
            .ToList();

    public static IReadOnlyList<Finding> ReadTestssl(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateArray()
            .Where(entry => !IsPassedCheck(Text(entry, "severity")))
            .Select(entry => new Finding(
                "testssl",
                Text(entry, "id"),
                Text(entry, "finding"),
                NamedRisk(Text(entry, "severity")),
                $"{Text(entry, "ip")}:{Text(entry, "port")}"))
            .ToList();
    }

    /// <summary>
    /// One finding per failed check of each operation, named by its Schemathesis code (ST101 and so on), and one per error,
    /// such as an operation the document describes in a way Schemathesis cannot test, or the server no longer answering.
    /// </summary>
    public static IReadOnlyList<Finding> ReadSchemathesis(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var findings = new List<Finding>();
        foreach (var testCase in XDocument.Load(reader).Descendants("testcase"))
        {
            var operation = (string?)testCase.Attribute("name") ?? string.Empty;
            foreach (var failure in testCase.Elements("failure"))
            {
                var codes = ((string?)failure.Attribute("message") ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                // The message lists the codes, the text gives each one's title in the order Schemathesis reported them.
                var titled = CheckTitleRegex().Matches(failure.Value)
                    .Select(match => (Code: match.Groups["code"].Value, Title: match.Groups["title"].Value.Trim()))
                    .Where(check => codes.Contains(check.Code, StringComparer.Ordinal))
                    .DistinctBy(check => check.Code, StringComparer.Ordinal)
                    .ToList();
                var untitled = codes.Where(code => !titled.Exists(check => string.Equals(check.Code, code, StringComparison.Ordinal))).Select(code => (Code: code, Title: code));
                findings.AddRange(titled.Concat(untitled).SelectMany(check => CheckLocations(check.Code, operation, failure.Value)
                    .Select(location => new Finding("schemathesis", check.Code, check.Title, CheckRisk(check.Code), location))));
            }

            findings.AddRange(testCase.Elements("error").Select(error =>
            {
                var title = error.Value.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Error";
                var id = title.ToLowerInvariant().Replace(' ', '-');
                return new Finding("schemathesis", id, title, string.Equals(id, "server-unavailable", StringComparison.Ordinal) ? Risk.High : Risk.Info, operation);
            }));
        }

        return findings;
    }

    /// <summary>The findings of the WebDAV, CalDAV and CardDAV fuzzer, each located by its request and its replay file.</summary>
    public static IReadOnlyList<Finding> ReadDavFuzz(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("findings").EnumerateArray()
            .Select(finding => new Finding("dav-fuzz", Text(finding, "id"), Text(finding, "name"), NamedRisk(Text(finding, "risk")), DavFuzzLocation(finding)))
            .ToList();
    }

    private static string Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    // A finding of the run as a whole has no request: its detail says what went wrong.
    private static string DavFuzzLocation(JsonElement finding)
    {
        var method = Text(finding, "method");
        if (method.Length == 0)
        {
            return Text(finding, "detail");
        }

        var answer = finding.TryGetProperty("status", out var status) && status.ValueKind == JsonValueKind.Number
            ? $"answered {status.GetInt32().ToString(CultureInfo.InvariantCulture)}"
            : "got no answer";
        var count = finding.GetProperty("count").GetInt32();
        var requests = count == 1 ? "1 request" : $"{count.ToString(CultureInfo.InvariantCulture)} requests";
        return $"{method} {Text(finding, "route")} {answer} ({requests}), replay {Text(finding, "replay")}";
    }

    // ZAP rates alerts 0 (informational) to 3 (high).
    private static Risk ZapRisk(string code) =>
        int.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value is >= 0 and <= 3 ? (Risk)value : Risk.Info;

    // ZAP files every address of a rule under one alert. Each one is judged apart: accepting the rule at one address must not
    // hide it at another. A piece of information is judged nowhere, so it stays one line.
    private static IReadOnlyList<string> ZapLocations(JsonElement instances, Risk risk)
    {
        var places = instances.EnumerateArray().Select(instance => $"{Text(instance, "method")} {Text(instance, "uri")}").Distinct(StringComparer.Ordinal).ToList();
        return places switch
        {
            [] => [string.Empty],
            [var first, _, ..] when risk == Risk.Info => [$"{first} ({places.Count.ToString(CultureInfo.InvariantCulture)} places)"],
            _ => places,
        };
    }

    // Nuclei and testssl.sh name their severities. testssl.sh WARN means a check could not run, which is reported, not judged.
    private static Risk NamedRisk(string severity) => severity.ToUpperInvariant() switch
    {
        "LOW" => Risk.Low,
        "MEDIUM" => Risk.Medium,
        "HIGH" => Risk.High,
        "CRITICAL" => Risk.Critical,
        _ => Risk.Info,
    };

    // Schemathesis numbers its checks by family: ST1xx judge the answer against the document, ST2xx how requests are
    // handled, ST3xx resources across requests, ST4xx authentication and access to other users' objects.
    private static Risk CheckRisk(string code) => code switch
    {
        "ST401" or "ST402" => Risk.Critical,
        "ST101" or "ST102" or "ST121" => Risk.High,
        "ST201" or "ST203" or DeletedResourceCheck => Risk.Medium,
        _ => Risk.Low,
    };

    // Schemathesis files every sequence of requests under one name. The deletion it judged is added, so that accepting one
    // route does not hide the same defect on another.
    private static IReadOnlyList<string> CheckLocations(string code, string operation, string failure)
    {
        if (!string.Equals(code, DeletedResourceCheck, StringComparison.Ordinal))
        {
            return [operation];
        }

        var deletions = DeletionRegex().Matches(failure)
            .Select(match => $"{operation}, after `{IdentifierRegex().Replace(match.Groups["request"].Value, "{id}")}`")
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return deletions.Count == 0 ? [operation] : deletions;
    }

    [GeneratedRegex(@"deleted with `(?<request>[^`]+)`", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex DeletionRegex();

    [GeneratedRegex(@"[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex IdentifierRegex();

    [GeneratedRegex(@"^- (?<code>ST\d{3}) (?<title>.+)$", RegexOptions.Multiline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex CheckTitleRegex();

    private static bool IsPassedCheck(string severity) =>
        string.Equals(severity, "OK", StringComparison.OrdinalIgnoreCase) || string.Equals(severity, "DEBUG", StringComparison.OrdinalIgnoreCase);
}
