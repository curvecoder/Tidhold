namespace Tidhold.SecurityScan.Evaluation;

/// <summary>The findings sorted by what they mean for a release.</summary>
/// <param name="Blocking">Findings at or above the threshold that nobody accepted: the release waits for a fix or an acceptance.</param>
/// <param name="Reported">Findings below the threshold, listed for information.</param>
/// <param name="Accepted">Findings that match an acceptance, with its reason.</param>
/// <param name="Unused">Acceptances no finding matched any more: candidates for removal from the file.</param>
internal sealed record EvaluationResult(
    IReadOnlyList<Finding> Blocking,
    IReadOnlyList<Finding> Reported,
    IReadOnlyList<(Finding Finding, string Reason)> Accepted,
    IReadOnlyList<AcceptedFinding> Unused)
{
    public bool Passed => Blocking.Count == 0;
}

/// <summary>Turns scanner findings into a pass or a fail for a release (ADR 0014).</summary>
internal static class FindingEvaluation
{
    public static EvaluationResult Evaluate(IReadOnlyList<Finding> findings, IReadOnlyList<AcceptedFinding> accepted, Risk failOn)
    {
        var blocking = new List<Finding>();
        var reported = new List<Finding>();
        var acceptedFindings = new List<(Finding, string)>();
        var used = new HashSet<AcceptedFinding>();
        foreach (var finding in findings)
        {
            var acceptance = accepted.FirstOrDefault(entry => entry.Covers(finding));
            if (acceptance is not null)
            {
                used.Add(acceptance);
                acceptedFindings.Add((finding, acceptance.Reason));
            }
            else if (finding.Risk >= failOn)
            {
                blocking.Add(finding);
            }
            else
            {
                reported.Add(finding);
            }
        }

        return new EvaluationResult(blocking, reported, acceptedFindings, accepted.Where(entry => !used.Contains(entry)).ToList());
    }
}
