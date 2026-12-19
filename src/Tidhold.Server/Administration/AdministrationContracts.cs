using Tidhold.Server.Accounts;

namespace Tidhold.Server.Administration;

/// <summary>An account as the administration list shows it.</summary>
/// <param name="InvitationPending">True while the user has not chosen a first password.</param>
/// <param name="LockedUntil">End of a lockout after failed sign-ins, or null.</param>
internal sealed record UserSummary(
    Guid Id,
    string UserName,
    string DisplayName,
    bool IsAdministrator,
    bool IsDisabled,
    bool InvitationPending,
    bool TwoFactorEnabled,
    int PasskeyCount,
    DateTimeOffset? LockedUntil);

internal sealed record CreateUserRequest(string UserName, string DisplayName, bool IsAdministrator);

internal sealed record CreatedUser(UserSummary User, IssuedAccountLink Link);
