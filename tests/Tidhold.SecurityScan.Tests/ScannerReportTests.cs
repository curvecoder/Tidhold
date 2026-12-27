using AwesomeAssertions;
using Tidhold.SecurityScan.Evaluation;

namespace Tidhold.SecurityScan.Tests;

public sealed class ScannerReportTests
{
    [Fact]
    public void ReadZap_WhenAnAlertHasSeveralAddresses_ReturnsAFindingForEachOne()
    {
        const string report = """
            {"site":[{"@name":"https://host.docker.internal:5001","alerts":[
              {"pluginid":"10038","alert":"Content Security Policy Header Not Set","riskcode":"2",
               "instances":[{"uri":"https://host.docker.internal:5001/s/x","method":"GET"},{"uri":"https://host.docker.internal:5001/","method":"GET"}]},
              {"pluginid":"10049","alert":"Storable and Cacheable Content","riskcode":"0","instances":[]}]}]}
            """;

        var findings = ScannerReport.ReadZap(report);

        findings.Should().BeEquivalentTo([
            new Finding("zap", "10038", "Content Security Policy Header Not Set", Risk.Medium, "GET https://host.docker.internal:5001/s/x"),
            new Finding("zap", "10038", "Content Security Policy Header Not Set", Risk.Medium, "GET https://host.docker.internal:5001/"),
            new Finding("zap", "10049", "Storable and Cacheable Content", Risk.Info, string.Empty),
        ]);
    }

    [Fact]
    public void ReadZap_WhenOneAddressOfAnAlertIsAccepted_StillReportsTheOthers()
    {
        const string report = """
            {"site":[{"alerts":[
              {"pluginid":"40018","alert":"SQL Injection","riskcode":"3",
               "instances":[{"uri":"https://host/api/files/content?path=a","method":"GET"},{"uri":"https://host/api/links","method":"POST"}]}]}]}
            """;
        var accepted = new AcceptedFinding("zap", "40018", "The path never reaches SQL.", "/api/files/content");

        var left = ScannerReport.ReadZap(report).Where(finding => !accepted.Covers(finding));

        left.Select(finding => finding.Location).Should().Equal("POST https://host/api/links");
    }

    [Fact]
    public void ReadZap_WhenTheServerAnsweredWithAnInternalError_ReturnsAHighFinding()
    {
        // ZAP calls it low. Here it is a defect of the server, whatever it leads to.
        const string report = """
            {"site":[{"alerts":[
              {"pluginid":"100000","alert":"A Server Error response code was returned by the server","riskcode":"1","instances":[{"uri":"https://host/api/files/move","method":"POST"}]},
              {"pluginid":"100000","alert":"A Client Error response code was returned by the server","riskcode":"0","instances":[]}]}]}
            """;

        var findings = ScannerReport.ReadZap(report);

        findings.Select(finding => finding.Risk).Should().Equal(Risk.High, Risk.Info);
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

    [Fact]
    public void ReadSchemathesis_WhenChecksFailed_ReturnsOneFindingPerCheckRatedByWhatItMeans()
    {
        const string report = """
            <?xml version="1.0" encoding="utf-8"?>
            <testsuites errors="1" failures="3" tests="4">
              <testsuite name="schemathesis">
                <testcase name="POST /api/account/api-tokens">
                  <failure type="failure" message="ST103, ST202">1. Test Case ID: eKqVUJ

            - ST202 Schema-valid request rejected

                Valid data should have been accepted

            - ST103 Undocumented status code

                Received: 400</failure>
                </testcase>
                <testcase name="GET /api/files">
                  <failure type="failure" message="ST101">- ST101 Server error</failure>
                </testcase>
                <testcase name="GET /api/admin/users">
                  <failure type="failure" message="ST401">- ST401 Authentication declared but not enforced</failure>
                </testcase>
                <testcase name="GET /api/files/content"><skipped /></testcase>
                <testcase name="GET /dav/{path}">
                  <error type="error">Schema Error

            Path parameter 'path' is not defined</error>
                </testcase>
              </testsuite>
            </testsuites>
            """;

        var findings = ScannerReport.ReadSchemathesis(report);

        findings.Should().BeEquivalentTo([
            new Finding("schemathesis", "ST202", "Schema-valid request rejected", Risk.Low, "POST /api/account/api-tokens"),
            new Finding("schemathesis", "ST103", "Undocumented status code", Risk.Low, "POST /api/account/api-tokens"),
            new Finding("schemathesis", "ST101", "Server error", Risk.High, "GET /api/files"),
            new Finding("schemathesis", "ST401", "Authentication declared but not enforced", Risk.Critical, "GET /api/admin/users"),
            new Finding("schemathesis", "schema-error", "Schema Error", Risk.Info, "GET /dav/{path}"),
        ]);
    }

    [Fact]
    public void ReadSchemathesis_WhenDeletedResourcesAreStillAvailable_ReturnsOneFindingPerDeletionWithItsRoute()
    {
        const string report = """
            <testsuites><testsuite name="schemathesis">
              <testcase name="Stateful tests"><failure type="failure" message="ST301">1. Test Case ID: EEMqQM

            - ST301 Deleted resource still available

                The resource was deleted with `DELETE /api/admin/users/022c1425-d049-4e80-a493-3480f52fc9a9/api-tokens`

            2. Test Case ID: b7RrTz

            - ST301 Deleted resource still available

                The resource was deleted with `DELETE /api/links/7d1c1425-d049-4e80-a493-3480f52fc9a9`</failure></testcase>
            </testsuite></testsuites>
            """;

        var findings = ScannerReport.ReadSchemathesis(report);

        findings.Should().BeEquivalentTo([
            new Finding("schemathesis", "ST301", "Deleted resource still available", Risk.Medium, "Stateful tests, after `DELETE /api/admin/users/{id}/api-tokens`"),
            new Finding("schemathesis", "ST301", "Deleted resource still available", Risk.Medium, "Stateful tests, after `DELETE /api/links/{id}`"),
        ]);
    }

    [Fact]
    public void ReadSchemathesis_WhenTheServerStoppedAnswering_ReturnsAHighFinding()
    {
        const string report = """
            <testsuites><testsuite name="schemathesis">
              <testcase name="Server"><error type="error">Server Unavailable

            https://host.docker.internal:5001 stopped responding.</error></testcase>
            </testsuite></testsuites>
            """;

        var findings = ScannerReport.ReadSchemathesis(report);

        findings.Should().ContainSingle().Which.Should().Be(new Finding("schemathesis", "server-unavailable", "Server Unavailable", Risk.High, "Server"));
    }

    [Fact]
    public void ReadDavFuzz_WhenTheReportHoldsFindings_ReturnsThemWithTheirRiskAndReplayFile()
    {
        const string report = """
            {"seed":7,"seconds":300,"requests":900,"statuses":{"207":800},"unanswered":0,"findings":[
              {"id":"dav-xxe","name":"XML external entity read a local file","risk":"Critical","method":"REPORT","status":207,
               "route":"/dav-calendars/{collection}/","count":2,"replay":"dav-fuzz/dav-xxe-001.http","detail":""},
              {"id":"dav-unready","name":"The instance no longer answers its readiness check","risk":"High","method":"","status":null,
               "route":"","count":1,"replay":"","detail":"/health/ready answered 503."}]}
            """;

        var findings = ScannerReport.ReadDavFuzz(report);

        findings.Should().BeEquivalentTo([
            new Finding("dav-fuzz", "dav-xxe", "XML external entity read a local file", Risk.Critical, "REPORT /dav-calendars/{collection}/ answered 207 (2 requests), replay dav-fuzz/dav-xxe-001.http"),
            new Finding("dav-fuzz", "dav-unready", "The instance no longer answers its readiness check", Risk.High, "/health/ready answered 503."),
        ]);
    }
}
