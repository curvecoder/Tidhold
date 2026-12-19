using Microsoft.AspNetCore.Identity;

namespace Tidhold.Server.Data;

/// <summary>An account of the instance.</summary>
internal sealed class TidholdUser : IdentityUser<Guid>
{
    /// <summary>Name shown to other users; the user name stays the sign-in identifier.</summary>
    public string DisplayName { get; set; } = string.Empty;
}
