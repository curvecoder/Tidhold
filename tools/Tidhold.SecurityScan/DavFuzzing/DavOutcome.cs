using Tidhold.SecurityScan.Evaluation;

namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>How the server answered one request.</summary>
/// <param name="Status">The status code, or null when no answer came.</param>
/// <param name="TimedOut">Whether the answer did not come within the timeout.</param>
/// <param name="ConnectionLost">Whether the connection was closed or reset before the answer ended.</param>
/// <param name="LeakedCanary">Whether the answer held the content of the canary file.</param>
/// <param name="RetryAfter">Whether the answer asked to try again later, as an overloaded server does.</param>
internal sealed record DavOutcome(int? Status, bool TimedOut, bool ConnectionLost, bool LeakedCanary, bool RetryAfter)
{
    public static DavOutcome Answered(int status, bool leakedCanary = false, bool retryAfter = false) => new(status, false, false, leakedCanary, retryAfter);

    public static DavOutcome Timeout() => new(null, true, false, false, false);

    public static DavOutcome Lost() => new(null, false, true, false, false);

    /// <summary>A request HttpClient could not send, which therefore says nothing about the server.</summary>
    public static DavOutcome Unsent() => new(null, false, false, false, false);
}

/// <summary>A kind of finding of the fuzzer: <paramref name="Id"/> is what <c>security/accepted-findings.json</c> names.</summary>
internal sealed record DavFindingKind(string Id, string Name, Risk Risk)
{
    public static readonly DavFindingKind ServerError = new("dav-500", "Unhandled server error", Risk.High);
    public static readonly DavFindingKind UnexpectedServerStatus = new("dav-5xx", "Unexpected 5xx answer", Risk.High);
    public static readonly DavFindingKind Hang = new("dav-hang", "No answer within the timeout, or connection lost", Risk.Medium);
    public static readonly DavFindingKind ExternalEntity = new("dav-xxe", "XML external entity read a local file", Risk.Critical);
    public static readonly DavFindingKind NotReady = new("dav-unready", "The instance no longer answers its readiness check", Risk.High);
    public static readonly DavFindingKind OutOfBounds = new("dav-bounds", "The run wrote outside the account", Risk.High);
}
