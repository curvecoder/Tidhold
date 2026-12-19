using AwesomeAssertions;
using Tidhold.SecurityScan.Evaluation;

namespace Tidhold.SecurityScan.Tests;

public sealed class FindingEvaluationTests
{
    private static readonly Finding MissingHeader = new("zap", "10038", "Content Security Policy Header Not Set", Risk.Medium, "GET /");
    private static readonly Finding CacheableContent = new("zap", "10049", "Storable and Cacheable Content", Risk.Info, "GET /");

    [Fact]
    public void Evaluate_WhenAFindingReachesTheThreshold_BlocksTheRelease()
    {
        var evaluation = FindingEvaluation.Evaluate([MissingHeader, CacheableContent], [], Risk.Medium);

        evaluation.Passed.Should().BeFalse();
        evaluation.Blocking.Should().Equal(MissingHeader);
        evaluation.Reported.Should().Equal(CacheableContent);
    }

    [Fact]
    public void Evaluate_WhenTheFindingIsAccepted_PassesAndKeepsTheReason()
    {
        var evaluation = FindingEvaluation.Evaluate([MissingHeader], [new AcceptedFinding("zap", "10038", "Set by the proxy")], Risk.Medium);

        evaluation.Passed.Should().BeTrue();
        evaluation.Accepted.Should().ContainSingle().Which.Should().Be((MissingHeader, "Set by the proxy"));
    }

    [Fact]
    public void Evaluate_WhenTheAcceptanceNamesAnotherPlace_StillBlocksTheFinding()
    {
        var localCertificate = new AcceptedFinding("zap", "10038", "Development certificate", "host.docker.internal");
        var onTheDomain = MissingHeader with { Location = "cloud.example.org/203.0.113.10:443" };

        var evaluation = FindingEvaluation.Evaluate([MissingHeader with { Location = "host.docker.internal/192.168.65.254:61500" }, onTheDomain], [localCertificate], Risk.Medium);

        evaluation.Blocking.Should().Equal(onTheDomain);
        evaluation.Accepted.Should().ContainSingle();
    }

    [Fact]
    public void Evaluate_WhenAnAcceptanceMatchesNothing_ListsItAsUnused()
    {
        var stale = new AcceptedFinding("nuclei", "exposed-sqlite", "Old");

        var evaluation = FindingEvaluation.Evaluate([CacheableContent], [stale], Risk.Low);

        evaluation.Passed.Should().BeTrue();
        evaluation.Unused.Should().Equal(stale);
    }
}
