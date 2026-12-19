namespace Tidhold.SecurityScan.Evaluation;

/// <summary>How serious a finding is, on the common scale the three scanners are mapped to.</summary>
internal enum Risk
{
    Info,
    Low,
    Medium,
    High,
    Critical,
}

/// <summary>One finding of a scanner: <paramref name="Id"/> is the rule or template that raised it, the key acceptances name.</summary>
internal sealed record Finding(string Tool, string Id, string Name, Risk Risk, string Location);

/// <summary>
/// A finding the maintainer looked at and accepts, with the reason recorded in <c>security/accepted-findings.json</c>. When
/// <paramref name="Where"/> is set, the acceptance only covers findings whose location contains it, so that a defect of the
/// throwaway instance (its development certificate) never hides the same defect on the real front.
/// </summary>
internal sealed record AcceptedFinding(string Tool, string Id, string Reason, string? Where = null)
{
    public bool Covers(Finding finding) =>
        string.Equals(Tool, finding.Tool, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Id, finding.Id, StringComparison.Ordinal)
        && (string.IsNullOrEmpty(Where) || finding.Location.Contains(Where, StringComparison.OrdinalIgnoreCase));
}
