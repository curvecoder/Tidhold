using AwesomeAssertions;
using Tidhold.SecurityScan.Evaluation;

namespace Tidhold.SecurityScan.Tests;

public sealed class ScannerReportTests
{
    [Fact]
    public void ReadZap_WhenAnAlertIsMedium_ReturnsAMediumFindingAtItsFirstAddress()
    {
        const string report = """
            {"site":[{"@name":"https://host.docker.internal:5001","alerts":[
              {"pluginid":"10038","alert":"Content Security Policy Header Not Set","riskcode":"2",
               "instances":[{"uri":"https://host.docker.internal:5001/s/x","method":"GET"},{"uri":"https://host.docker.internal:5001/","method":"GET"}]},
              {"pluginid":"10049","alert":"Storable and Cacheable Content","riskcode":"0","instances":[]}]}]}
            """;

        var findings = ScannerReport.ReadZap(report);

        findings.Should().BeEquivalentTo([
            new Finding("zap", "10038", "Content Security Policy Header Not Set", Risk.Medium, "GET https://host.docker.internal:5001/s/x (2 places)"),
            new Finding("zap", "10049", "Storable and Cacheable Content", Risk.Info, string.Empty),
        ]);
    }

    [Fact]
    public void ReadNuclei_WhenLinesHoldFindings_ReturnsOnePerLineWithItsSeverity()
    {
        string[] lines =
        [
            """{"template-id":"http-missing-security-headers","info":{"name":"HTTP Missing Security Headers","severity":"info"},"matched-at":"https://host.docker.internal:5001/"}""",
            string.Empty,
            """{"template-id":"exposed-sqlite","info":{"name":"Exposed SQLite file","severity":"high"},"matched-at":"https://host.docker.internal:5001/tidhold.db"}""",
        ];

        var findings = ScannerReport.ReadNuclei(lines);

        findings.Should().BeEquivalentTo([
            new Finding("nuclei", "http-missing-security-headers", "HTTP Missing Security Headers", Risk.Info, "https://host.docker.internal:5001/"),
            new Finding("nuclei", "exposed-sqlite", "Exposed SQLite file", Risk.High, "https://host.docker.internal:5001/tidhold.db"),
        ]);
    }

    [Fact]
    public void ReadTestssl_WhenEntriesHaveSeverities_KeepsOnlyRealFindings()
    {
        const string report = """
            [{"id":"TLS1","ip":"cloud.example.com/203.0.113.4","port":"443","severity":"INFO","finding":"not offered"},
             {"id":"BREACH","ip":"cloud.example.com/203.0.113.4","port":"443","severity":"MEDIUM","finding":"potentially VULNERABLE, gzip"},
             {"id":"cipherlist_3DES_IDEA","ip":"cloud.example.com/203.0.113.4","port":"443","severity":"OK","finding":"not offered"}]
            """;

        var findings = ScannerReport.ReadTestssl(report);

        findings.Should().BeEquivalentTo([
            new Finding("testssl", "TLS1", "not offered", Risk.Info, "cloud.example.com/203.0.113.4:443"),
            new Finding("testssl", "BREACH", "potentially VULNERABLE, gzip", Risk.Medium, "cloud.example.com/203.0.113.4:443"),
        ]);
    }
}
