namespace Tidhold.Server.Administration;

/// <summary>Who may reach the administration of the instance.</summary>
internal sealed class AdministrationOptions
{
    public const string SectionName = "Tidhold:Administration";

    /// <summary>Networks, in CIDR form, administration answers from; empty allows every network.</summary>
    public IReadOnlyList<string> AllowedNetworks { get; init; } = [];
}
