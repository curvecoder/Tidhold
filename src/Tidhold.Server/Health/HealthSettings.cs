namespace Tidhold.Server.Health;

internal sealed class HealthSettings
{
    public const string SectionName = "Tidhold:Health";

    /// <summary>How long a readiness answer is reused, so polling does not repeat disk work; zero turns the cache off.</summary>
    public TimeSpan CacheDuration { get; init; } = TimeSpan.FromSeconds(5);
}
