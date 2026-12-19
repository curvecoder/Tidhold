using System.Net;

namespace Tidhold.Server.Administration;

/// <summary>The networks administration answers from (setting <c>Tidhold:Administration:AllowedNetworks</c>).</summary>
internal sealed class AdministrationNetworks(IEnumerable<string> networks)
{
    private readonly IReadOnlyList<IPNetwork> _networks = [.. networks.Select(IPNetwork.Parse)];

    public static bool IsValid(string network) => IPNetwork.TryParse(network, out _);

    public bool Allows(IPAddress? address)
    {
        if (_networks.Count == 0)
        {
            return true;
        }

        // An unknown address cannot be proved to be inside, so a restricted administration refuses it.
        if (address is null)
        {
            return false;
        }

        var normalized = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return _networks.Any(network => network.Contains(normalized));
    }
}
