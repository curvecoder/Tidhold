using Microsoft.AspNetCore.Identity;

namespace Tidhold.Server.Data;

/// <summary>A role that grants rights on the instance itself, such as administration; sharing uses groups instead.</summary>
internal sealed class TidholdRole : IdentityRole<Guid>;
