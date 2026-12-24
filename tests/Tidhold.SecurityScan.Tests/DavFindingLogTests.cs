using AwesomeAssertions;
using Tidhold.SecurityScan.DavFuzzing;

namespace Tidhold.SecurityScan.Tests;

public sealed class DavFindingLogTests
{
    [Fact]
    public void Record_WhenTheSameKindMethodStatusAndRouteRepeat_KeepsOneFindingWithTheFirstRequestAndItsCount()
    {
        var log = new DavFindingLog();
        var first = Request(1, "PROPFIND", "/dav/{path}");

        var firstIsNew = log.Record(first, DavOutcome.Answered(500), DavFindingKind.ServerError);
        var secondIsNew = log.Record(Request(2, "PROPFIND", "/dav/{path}"), DavOutcome.Answered(500), DavFindingKind.ServerError);

        firstIsNew.Should().BeTrue();
        secondIsNew.Should().BeFalse();
        log.Findings.Should().ContainSingle().Which.Should().Match<DavFinding>(finding => finding.FirstRequest == first && finding.Count == 2);
    }

    [Fact]
    public void Record_WhenTheRouteShapeDiffers_KeepsOneFindingForEach()
    {
        var log = new DavFindingLog();

        log.Record(Request(1, "PROPFIND", "/dav/{path}"), DavOutcome.Answered(500), DavFindingKind.ServerError);
        log.Record(Request(2, "PROPFIND", "/dav-calendars/{collection}/"), DavOutcome.Answered(500), DavFindingKind.ServerError);

        log.Findings.Select(finding => finding.Route).Should().Equal("/dav/{path}", "/dav-calendars/{collection}/");
    }

    [Fact]
    public void Record_WhenTheMethodOrStatusDiffers_KeepsOneFindingForEach()
    {
        var log = new DavFindingLog();

        log.Record(Request(1, "PROPFIND", "/dav/{path}"), DavOutcome.Answered(500), DavFindingKind.ServerError);
        log.Record(Request(2, "REPORT", "/dav/{path}"), DavOutcome.Answered(500), DavFindingKind.ServerError);
        log.Record(Request(3, "REPORT", "/dav/{path}"), DavOutcome.Answered(504), DavFindingKind.UnexpectedServerStatus);

        log.Findings.Should().HaveCount(3);
    }

    [Fact]
    public void RecordRunProblem_WhenTheInstanceStoppedAnswering_KeepsItWithoutARequest()
    {
        var log = new DavFindingLog();

        log.RecordRunProblem(DavFindingKind.NotReady, "/health/ready answered 503.");

        log.Findings.Should().ContainSingle().Which.Should().Match<DavFinding>(finding => finding.FirstRequest == null && finding.Detail == "/health/ready answered 503.");
    }

    private static DavRequest Request(int number, string method, string route) =>
        new(number, method, "/dav/x", route, [], ReadOnlyMemory<byte>.Empty, DavCredential.Files, string.Empty, ExceedsLimit: false);
}
