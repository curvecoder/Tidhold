namespace Tidhold.Server.Links;

/// <summary>A link to create on a file or folder of the caller's home.</summary>
internal sealed record LinkRequest(string Path, DateTimeOffset ExpiresAt, string? Password, int? DownloadLimit);

/// <summary>A created link; <paramref name="Token"/> is shown this once and never again.</summary>
internal sealed record LinkCreated(Guid Id, string Token, DateTimeOffset ExpiresAt);

/// <summary>What the interface offers when creating a link; the server checks the same limits again.</summary>
internal sealed record LinkLimits(int DefaultDays, int MaximumDays, int PasswordMinimumLength, int PasswordMaximumLength, int MaximumDownloadLimit);

/// <summary>A link of the caller, without its token.</summary>
internal sealed record LinkSummary(
    Guid Id,
    string Path,
    string Name,
    bool IsFolder,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    bool HasPassword,
    int? DownloadLimit,
    int Downloads);
