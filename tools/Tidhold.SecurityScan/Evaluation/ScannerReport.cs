using System.Globalization;
using System.Text.Json;

namespace Tidhold.SecurityScan.Evaluation;

/// <summary>Reads the reports of ZAP (JSON), Nuclei (JSON lines) and testssl.sh (JSON) into findings.</summary>
internal static class ScannerReport
{
    public static IReadOnlyList<Finding> ReadZap(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("site").EnumerateArray()
            .SelectMany(site => site.GetProperty("alerts").EnumerateArray())
            .Select(alert => new Finding(
                "zap",
                Text(alert, "pluginid"),
                Text(alert, "alert"),
                ZapRisk(Text(alert, "riskcode")),
                ZapLocation(alert.GetProperty("instances"))))
            .ToList();
    }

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

    private static string Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    // ZAP rates alerts 0 (informational) to 3 (high).
    private static Risk ZapRisk(string code) =>
        int.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value is >= 0 and <= 3 ? (Risk)value : Risk.Info;

    private static string ZapLocation(JsonElement instances)
    {
        var count = instances.GetArrayLength();
        if (count == 0)
        {
            return string.Empty;
        }

        var first = instances[0];
        var place = $"{Text(first, "method")} {Text(first, "uri")}";
        return count == 1 ? place : $"{place} ({count.ToString(CultureInfo.InvariantCulture)} places)";
    }

    // Nuclei and testssl.sh name their severities; testssl.sh WARN means a check could not run, which is reported, not judged.
    private static Risk NamedRisk(string severity) => severity.ToUpperInvariant() switch
    {
        "LOW" => Risk.Low,
        "MEDIUM" => Risk.Medium,
        "HIGH" => Risk.High,
        "CRITICAL" => Risk.Critical,
        _ => Risk.Info,
    };

    private static bool IsPassedCheck(string severity) =>
        string.Equals(severity, "OK", StringComparison.OrdinalIgnoreCase) || string.Equals(severity, "DEBUG", StringComparison.OrdinalIgnoreCase);
}
