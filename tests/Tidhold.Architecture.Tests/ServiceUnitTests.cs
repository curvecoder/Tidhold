using AwesomeAssertions;

namespace Tidhold.Architecture.Tests;

/// <summary>
/// The systemd unit shipped in deploy/systemd: the restrictions it sets must leave room for the bubblewrap sandboxes of
/// previews and thumbnails, and keep the server off the Internet. Checked by hand once in a container running systemd
/// (docs/operations/hardening.md). These tests keep the checked lines from drifting.
/// </summary>
public sealed class ServiceUnitTests
{
    private static readonly IReadOnlyList<string> Lines = File.ReadAllLines(
        Path.Combine(SolutionDirectory.Path, "deploy", "systemd", "tidhold.service"));

    [Fact]
    public void RestrictAddressFamilies_WhenSandboxesUseBubblewrap_AllowsNetlink()
    {
        // bubblewrap sets up the loopback interface of a sandbox through a netlink socket. Without it every sandbox fails.
        Values("RestrictAddressFamilies").Should().Contain("AF_NETLINK");
    }

    [Fact]
    public void SystemCallFilter_WhenSandboxesUseBubblewrap_AllowsMountCalls()
    {
        Values("SystemCallFilter").Should().Contain(["@system-service", "@mount"]);
    }

    [Fact]
    public void IPAddressDeny_WhenServerRuns_DeniesEveryAddressOutsideTheAllowList()
    {
        Values("IPAddressDeny").Should().Equal("any");
        Values("IPAddressAllow").Should().Contain(["localhost", "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16"]);
    }

    [Fact]
    public void Namespaces_WhenSandboxesUseBubblewrap_AreNotRestricted()
    {
        Values("RestrictNamespaces").Should().BeEmpty();
        Values("PrivateUsers").Should().BeEmpty();
    }

    private static List<string> Values(string key) =>
    [
        .. Lines
            .Where(line => line.StartsWith(key + "=", StringComparison.Ordinal))
            .SelectMany(line => line[(key.Length + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries)),
    ];
}
