using Tidhold.Server.Accounts;

namespace Tidhold.Server.Administration;

/// <summary>An account as the administration list shows it.</summary>
/// <param name="InvitationPending">True while the user has not chosen a first password.</param>
/// <param name="LockedUntil">End of a lockout after failed sign-ins, or null.</param>
/// <param name="QuotaBytes">The account's own limit: null follows the default, 0 means no limit.</param>
/// <param name="LimitBytes">The limit that applies, null when there is none.</param>
/// <param name="UsedBytes">Bytes of the home and the trash together.</param>
/// <param name="RequestLimit">The account's own requests per window, null when it follows the global limit.</param>
/// <param name="IsServiceAccount">True for an account of a program, which writes in the chat with a token (ADR 0041).</param>
/// <param name="ApiTokenCount">API tokens the account holds.</param>
internal sealed record UserSummary(
    Guid Id,
    string UserName,
    string DisplayName,
    bool IsAdministrator,
    bool IsDisabled,
    bool InvitationPending,
    bool TwoFactorEnabled,
    int PasskeyCount,
    DateTimeOffset? LockedUntil,
    long? QuotaBytes,
    long? LimitBytes,
    long UsedBytes,
    int? RequestLimit,
    bool IsServiceAccount,
    int ApiTokenCount);

/// <summary>An account's own requests per window: null follows <c>Tidhold:RateLimiting:PermitLimit</c>.</summary>
internal sealed record RequestLimitRequest(int? Permits);

/// <summary>An account's own storage limit: null follows the default, 0 means no limit.</summary>
internal sealed record QuotaRequest(long? Bytes);

internal sealed record CreateUserRequest(string UserName, string DisplayName, bool IsAdministrator);

internal sealed record CreatedUser(UserSummary User, IssuedAccountLink Link);

/// <summary>An account deleted by an administrator whose files are still kept on the disk.</summary>
internal sealed record DeletedAccountSummary(
    Guid Id,
    string UserName,
    string DisplayName,
    string? LocationName,
    long SizeBytes,
    string DeletedBy,
    DateTimeOffset DeletedAt);

internal sealed record DeletedAccountListing(IReadOnlyList<DeletedAccountSummary> Accounts);
