namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>
/// A finding of the fuzzer, with the first request that raised it. <paramref name="Detail"/> describes the findings of the
/// run itself, which no single request raised.
/// </summary>
internal sealed record DavFinding(DavFindingKind Kind, string Method, int? Status, string Route, DavRequest? FirstRequest, int Count, string Detail);

/// <summary>The findings of a run, one per kind, method, status and route shape, so that a flaw met a thousand times is listed once.</summary>
internal sealed class DavFindingLog
{
    private readonly List<DavFinding> _findings = [];
    private readonly Dictionary<(string Kind, string Method, int? Status, string Route), int> _positions = [];

    public IReadOnlyList<DavFinding> Findings => _findings;

    /// <summary>Keeps a finding once for each kind, method, status and route.</summary>
    /// <returns>Whether the request raised a finding not seen before.</returns>
    public bool Record(DavRequest request, DavOutcome outcome, DavFindingKind kind)
    {
        var key = (kind.Id, request.Method, outcome.Status, request.Route);
        if (_positions.TryGetValue(key, out var position))
        {
            _findings[position] = _findings[position] with { Count = _findings[position].Count + 1 };
            return false;
        }

        _positions[key] = _findings.Count;
        _findings.Add(new DavFinding(kind, request.Method, outcome.Status, request.Route, request, 1, string.Empty));
        return true;
    }

    /// <summary>Records a finding about the run as a whole, such as a server that stopped answering.</summary>
    public void RecordRunProblem(DavFindingKind kind, string detail) =>
        _findings.Add(new DavFinding(kind, string.Empty, null, string.Empty, null, 1, detail));
}
