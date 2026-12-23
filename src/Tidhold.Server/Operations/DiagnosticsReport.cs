namespace Tidhold.Server.Operations;

/// <summary>State of the server shown to an administrator. It holds no secret, so it can be sent along with a question.</summary>
internal sealed record DiagnosticsReport(
    string Version,
    DateTimeOffset StartedAt,
    string Runtime,
    string OperatingSystem,
    long MemoryBytes,
    string DataDirectory,
    IReadOnlyList<CheckView> Checks,
    ProxyView Proxy,
    PreviewsView Previews,
    IReadOnlyList<string> Channels,
    int RecentErrors,
    UpdateFailureReport? LastUpdateFailure,
    BackupStatusReport? LastBackup);

/// <summary>Result of one health check.</summary>
internal sealed record CheckView(string Name, string Status, string? Description);

/// <summary>
/// How this request reached the server: <paramref name="Forwarding"/> is <c>applied</c> when a trusted proxy's
/// X-Forwarded-For was used, <c>ignored</c> when a proxy sent it without being trusted, <c>direct</c> otherwise.
/// </summary>
internal sealed record ProxyView(string ClientAddress, string Scheme, string Forwarding, int KnownProxies, int KnownNetworks);

/// <summary>Whether thumbnails run in a sandbox and Office documents can be previewed, and the last preview that failed.</summary>
internal sealed record PreviewsView(bool ThumbnailSandbox, bool OfficePreviews, Previews.PreviewFailure? LastFailure);
