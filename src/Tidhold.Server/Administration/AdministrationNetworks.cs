using System.Net;
using Tidhold.Server.Access;

namespace Tidhold.Server.Administration;

/// <summary>The networks administration answers from according to the settings file (setting <c>Tidhold:Administration:AllowedNetworks</c>).</summary>
internal sealed class AdministrationNetworks(IEnumerable<string> networks)
{
    public static bool IsValid(string network) => IPNetwork.TryParse(network, out _);

    /// <summary>The networks of the settings file. Empty when the file names none, and the database list applies (ADR 0039).</summary>
    public NetworkAllowList List { get; } = new([.. networks.Select(IPNetwork.Parse)]);

    public bool Allows(IPAddress? address) => List.Allows(address);
}
