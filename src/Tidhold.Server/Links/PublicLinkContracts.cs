namespace Tidhold.Server.Links;

/// <summary>A link to create on a file or folder of the caller's home.</summary>
/// <param name="Drop">Whether visitors send files into the folder instead of reading it.</param>
/// <param name="DropLimitMegabytes">Amount a drop link may receive in all. The highest allowed when not given.</param>
internal sealed record LinkRequest(string Path, DateTimeOffset ExpiresAt, string? Password = null, int? DownloadLimit = null, bool Drop = false, int? DropLimitMegabytes = null);

/// <summary>A created link. <paramref name="Token"/> is shown this once and never again.</summary>
internal sealed record LinkCreated(Guid Id, string Token, DateTimeOffset ExpiresAt);

/// <summary>What the interface offers when creating a link. The server checks the same limits again.</summary>
internal sealed record LinkLimits(int DefaultDays, int MaximumDays, int PasswordMinimumLength, int PasswordMaximumLength, int MaximumDownloadLimit, int MaximumDropMegabytes);

/// <summary>A link of the caller, without its token.</summary>
/// <param name="Suspended">Whether the lockdown keeps the link from working until it is lifted (ADR 0040).</param>
internal sealed record LinkSummary(
    Guid Id,
    string Path,
    string Name,
    bool IsFolder,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    bool HasPassword,
    int? DownloadLimit,
    int Downloads,
    bool IsDrop,
    long? DropLimitBytes,
    long DroppedBytes,
    bool Suspended);
