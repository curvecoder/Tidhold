namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>
/// The limits of a WebDAV, CalDAV and CardDAV fuzzing run. The body limits mirror the server's defaults
/// (<c>Tidhold:Accounts:RequestBodyLimit</c> for WebDAV requests other than <c>PUT</c>, <c>Tidhold:Calendars:MaximumRequestBytes</c>
/// for calendars and contacts), so that most bodies are read by the handlers and a few test the limits themselves.
/// </summary>
internal sealed record DavFuzzSettings
{
    /// <summary>Pause after each request, so that a run stays far below the raised rate limit and leaves the server time for its background work.</summary>
    public TimeSpan DelayBetweenRequests { get; init; } = TimeSpan.FromMilliseconds(5);

    /// <summary>Largest body of a WebDAV request other than <c>PUT</c> the server reads.</summary>
    public int DavBodyLimitBytes { get; init; } = 16 * 1024;

    /// <summary>Largest body of a calendars and contacts request the server reads.</summary>
    public int PimBodyLimitBytes { get; init; } = 1024 * 1024;

    /// <summary>Largest file a <c>PUT</c> on WebDAV sends when it stays within the limits. Kept small so that a long run does not fill the disk.</summary>
    public int PutBodyMaximumBytes { get; init; } = 64 * 1024;

    /// <summary>Share of requests, in percent, whose body is above the limit of its route.</summary>
    public int OversizedBodyPercent { get; init; } = 2;

    /// <summary>Share of requests, in percent, sent with a broken <c>Authorization</c> header or none.</summary>
    public int WithoutValidCredentialsPercent { get; init; } = 8;

    /// <summary>Most bytes of an answer read: enough to find the canary, without holding a large file in memory.</summary>
    public int ResponseReadLimitBytes { get; init; } = 4 * 1024 * 1024;

    /// <summary>Requests after which the targets are put back, since the fuzzer itself deletes and moves them.</summary>
    public int RequestsBetweenRestores { get; init; } = 250;

    /// <summary>Lock tokens the server handed out that later requests may name, the newest kept.</summary>
    public int KeptLockTokens { get; init; } = 20;

    /// <summary>Share of requests, in percent, aimed at the routes of synchronisation clients.</summary>
    public int SynchronisationPercent { get; init; } = 20;

    /// <summary>Uploads in parts the server began that later requests may name, the newest kept.</summary>
    public int KeptUploads { get; init; } = 5;

    /// <summary>Connection failures in a row after which the run checks whether the server still answers, and stops when it does not.</summary>
    public int FailuresBeforeHealthCheck { get; init; } = 5;

    /// <summary>
    /// Names of the data folder's top level that the server may create during a run: the database and its journals, the
    /// probes of the health checks, the preview cache, backups, logs, keys and the default storage location.
    /// </summary>
    public IReadOnlyList<string> ExpectedDataEntryPrefixes { get; init; } = ["tidhold.db", ".probe-", "cache", "backups", "logs", "keys", "files"];

    /// <summary>Folders below the data folder's parent searched for entries the fuzzer named, the data folder excepted.</summary>
    public int OutsideSearchDepth { get; init; } = 6;
}
