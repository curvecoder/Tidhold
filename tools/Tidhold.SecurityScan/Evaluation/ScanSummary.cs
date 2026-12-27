using System.Text;

namespace Tidhold.SecurityScan.Evaluation;

/// <summary>Writes the evaluation as Markdown, for the console and <c>summary.md</c> beside the reports.</summary>
internal static class ScanSummary
{
    public static string Format(EvaluationResult result, IReadOnlyList<string> reportsRead, IReadOnlyList<string> reportsMissing, Risk failOn, IReadOnlyList<string> expectedAbsent)
    {
        var text = new StringBuilder();
        text.AppendLine("# Security scan summary").AppendLine();
        text.AppendLine($"Reports read: {List(reportsRead)}. Not found: {List(reportsMissing)}.").AppendLine();
        text.AppendLine(Verdict(result, reportsRead.Count, failOn, expectedAbsent));
        AppendFindings(text, "Blocking", result.Blocking.Select(finding => (finding, string.Empty)), "Where");
        AppendFindings(text, "Accepted", result.Accepted.Select(entry => (entry.Finding, entry.Reason)), "Reason");
        AppendFindings(text, "Below the threshold", result.Reported.Select(finding => (finding, string.Empty)), "Where");
        if (result.Unused.Count > 0)
        {
            text.AppendLine().AppendLine("## Accepted findings no longer seen").AppendLine();
            foreach (var entry in result.Unused)
            {
                text.AppendLine($"- {entry.Tool} {entry.Id}: {entry.Reason}");
            }
        }

        return text.ToString();
    }

    private static void AppendFindings(StringBuilder text, string title, IEnumerable<(Finding Finding, string Reason)> rows, string lastColumn)
    {
        var list = rows.ToList();
        if (list.Count == 0)
        {
            return;
        }

        text.AppendLine().AppendLine($"## {title}").AppendLine();
        text.AppendLine($"| Tool | Id | Risk | Name | {lastColumn} |").AppendLine("|------|----|------|------|------|");
        foreach (var (finding, reason) in list)
        {
            var last = string.IsNullOrEmpty(reason) ? finding.Location : reason;
            text.AppendLine($"| {finding.Tool} | {Cell(finding.Id)} | {finding.Risk} | {Cell(finding.Name)} | {Cell(last)} |");
        }
    }

    private static string Verdict(EvaluationResult result, int reportsRead, Risk failOn, IReadOnlyList<string> expectedAbsent)
    {
        if (reportsRead == 0 && expectedAbsent.Count == 0)
        {
            return "Result: NOT RUN. No scanner report was found: nothing was scanned.";
        }

        if (expectedAbsent.Count > 0)
        {
            return $"Result: INCOMPLETE. A scanner ran without writing {List(expectedAbsent)}; what it covers was not tested.";
        }

        return result.Passed
            ? $"Result: PASSED. No finding at or above {failOn} is left unaccepted."
            : $"Result: FAILED. {result.Blocking.Count} finding(s) at or above {failOn} must be fixed or accepted with a reason.";
    }

    private static string List(IReadOnlyList<string> names) => names.Count == 0 ? "none" : string.Join(", ", names);

    private static string Cell(string value) => value.Replace("|", "\\|", StringComparison.Ordinal).ReplaceLineEndings(" ");
}
