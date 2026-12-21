namespace Tidhold.Server.Health;

internal sealed class HealthSettings
{
    public const string SectionName = "Tidhold:Health";

    /// <summary>How long a readiness answer is reused, so polling does not repeat disk work; zero turns the cache off.</summary>
    public TimeSpan CacheDuration { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Longest wait for one storage location to answer; a disk mounted from the network that stops answering would
    /// otherwise hang the checks and the diagnostics page.
    /// </summary>
    public TimeSpan StorageProbeTimeout { get; init; } = TimeSpan.FromSeconds(10);
}
