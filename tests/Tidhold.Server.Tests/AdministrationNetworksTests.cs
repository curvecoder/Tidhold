using System.Net;
using AwesomeAssertions;
using Tidhold.Server.Administration;

namespace Tidhold.Server.Tests;

public sealed class AdministrationNetworksTests
{
    [Theory]
    [InlineData("192.168.1.20", true)]
    [InlineData("::ffff:192.168.1.20", true)]
    [InlineData("192.168.2.20", false)]
    [InlineData("fd00::5", true)]
    [InlineData("2001:db8::1", false)]
    public void Allows_WhenNetworksAreSet_AcceptsOnlyAddressesInside(string address, bool expected)
    {
        var networks = new AdministrationNetworks(["192.168.1.0/24", "fd00::/8"]);

        var allowed = networks.Allows(IPAddress.Parse(address));

        allowed.Should().Be(expected);
    }

    [Fact]
    public void Allows_WhenTheNetworkIsWrittenInItsMappedForm_AcceptsItsIPv4Addresses()
    {
        var networks = new AdministrationNetworks(["::ffff:192.168.1.0/120"]);

        networks.Allows(IPAddress.Parse("192.168.1.5")).Should().BeTrue();
        networks.Allows(IPAddress.Parse("192.168.2.5")).Should().BeFalse();
    }

    [Fact]
    public void Allows_WhenNoNetworkIsSet_AcceptsEveryAddress()
    {
        var networks = new AdministrationNetworks([]);

        networks.Allows(IPAddress.Parse("203.0.113.9")).Should().BeTrue();
        networks.Allows(address: null).Should().BeTrue();
    }

    [Fact]
    public void Allows_WhenNetworksAreSetAndAddressIsUnknown_Refuses()
    {
        var networks = new AdministrationNetworks(["10.0.0.0/8"]);

        networks.Allows(address: null).Should().BeFalse();
    }
}
