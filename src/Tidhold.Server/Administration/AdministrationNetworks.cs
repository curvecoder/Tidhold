using System.Net;
using Tidhold.Server.Access;
using Tidhold.Server.Blocking;

namespace Tidhold.Server.Administration;

/// <summary>The networks administration answers from according to the settings file (setting <c>Tidhold:Administration:AllowedNetworks</c>).</summary>
internal sealed class AdministrationNetworks(IEnumerable<string> networks)
{
    public static bool IsValid(string network) => BlockedRange.Parse(network) is not null;

    /// <summary>The networks of the settings file. Empty when the file names none, and the database list applies (ADR 0039).</summary>
    public NetworkAllowList List { get; } = new([.. networks.Select(Read)]);

    public bool Allows(IPAddress? address) => List.Allows(address);

    // In the IPv4 form clients are compared in, as the lists kept in the database are.
    private static IPNetwork Read(string network) =>
        BlockedRange.Parse(network) ?? throw new FormatException($"\"{network}\" in Tidhold:Administration:AllowedNetworks is not a network.");
}
