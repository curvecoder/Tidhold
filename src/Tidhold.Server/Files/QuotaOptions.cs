using Tidhold.Server.Settings;

namespace Tidhold.Server.Files;

/// <summary>Settings of the storage quotas (ADR 0021).</summary>
[AppliesAtOnce]
internal sealed class QuotaOptions
{
    public const string SectionName = "Tidhold:Quotas";

    /// <summary>Limit in bytes of the accounts that have none of their own, and 0 means no limit.</summary>
    public long DefaultBytes { get; init; }

    /// <summary>How long the measured usage of an account is reused before its home is walked again.</summary>
    public TimeSpan UsageCacheDuration { get; init; } = TimeSpan.FromMinutes(5);
}
