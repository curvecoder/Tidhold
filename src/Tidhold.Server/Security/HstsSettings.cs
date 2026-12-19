namespace Tidhold.Server.Security;

/// <summary>Strict-Transport-Security sent outside development; the defaults leave other subdomains of the domain free to stay on HTTP.</summary>
internal sealed class HstsSettings
{
    public const string SectionName = "Tidhold:Hsts";

    public TimeSpan MaxAge { get; init; } = TimeSpan.FromDays(365);

    public bool IncludeSubDomains { get; init; }

    public bool Preload { get; init; }
}
