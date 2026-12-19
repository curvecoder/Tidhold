using Microsoft.AspNetCore.Identity;

namespace Tidhold.Server.Data;

/// <summary>An account of the instance.</summary>
internal sealed class TidholdUser : IdentityUser<Guid>
{
    /// <summary>Name shown to other users; the user name stays the sign-in identifier.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Lockouts since the last successful sign-in; each one doubles the next lockout.</summary>
    public int ConsecutiveLockouts { get; set; }

    /// <summary>Set by an administrator: the account keeps its data but cannot sign in, and its sessions end.</summary>
    public bool IsDisabled { get; set; }
}
