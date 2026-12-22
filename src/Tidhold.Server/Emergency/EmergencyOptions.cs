namespace Tidhold.Server.Emergency;

/// <summary>Where the server finds the requests of <c>tidholdctl lockdown</c> and <c>tidholdctl recover-admin</c> (ADR 0040).</summary>
internal sealed class EmergencyOptions
{
    public const string SectionName = "Tidhold:Emergency";

    /// <summary>
    /// Name of the file that <c>tidholdctl lockdown</c> writes in the data directory and the server reads at start, then deletes.
    /// </summary>
    public string LockdownRequestFile { get; init; } = "lockdown";

    /// <summary>
    /// Name of the file that <c>tidholdctl recover-admin</c> writes in the data directory and the server reads at start, then
    /// deletes.
    /// </summary>
    public string AdministratorRecoveryRequestFile { get; init; } = "recover-administrator";

    /// <summary>
    /// Longest time a recovery link may still work when the server reads its request. A request whose link lasts longer is
    /// refused: a copied link must not stay usable for days.
    /// </summary>
    public TimeSpan MaximumRecoveryLinkLifetime { get; init; } = TimeSpan.FromDays(1);
}
