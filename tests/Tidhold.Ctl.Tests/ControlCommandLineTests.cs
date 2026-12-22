using AwesomeAssertions;

namespace Tidhold.Ctl.Tests;

public sealed class ControlCommandLineTests
{
    [Theory]
    [InlineData("update /tmp/tidhold-1.0.0.tar.gz", "Update", "/tmp/tidhold-1.0.0.tar.gz", false)]
    [InlineData("rollback", "Rollback", null, false)]
    [InlineData("rollback --restore-database", "Rollback", null, true)]
    [InlineData("status", "Status", null, false)]
    [InlineData("prune", "Prune", null, false)]
    public void Parse_WhenTheArgumentsAreValid_ReturnsTheCommand(string line, string verb, string? archive, bool restoreDatabase)
    {
        var command = ControlCommandLine.Parse(line.Split(' '));

        command.Should().Be(new ControlCommand(Enum.Parse<ControlVerb>(verb), archive, restoreDatabase));
    }

    [Fact]
    public void Parse_WhenUpdateAllowsGoingBack_SaysSo()
    {
        var command = ControlCommandLine.Parse(["update", "/tmp/tidhold-1.0.0.tar.gz", "--allow-downgrade"]);

        command.Should().Be(new ControlCommand(ControlVerb.Update, "/tmp/tidhold-1.0.0.tar.gz", RestoreDatabase: false, AllowDowngrade: true));
    }

    [Theory]
    [InlineData("allowed-networks clear", "All")]
    [InlineData("allowed-networks clear --all", "All")]
    [InlineData("allowed-networks clear --administration", "Administration")]
    [InlineData("allowed-networks clear --signed-in-area", "SignedInArea")]
    public void Parse_WhenAllowedNetworksAreCleared_NamesTheLists(string line, string lists)
    {
        var command = ControlCommandLine.Parse(line.Split(' '));

        command.Should().Be(new ControlCommand(ControlVerb.ClearAllowedNetworks, null, RestoreDatabase: false, NetworkLists: Enum.Parse<NetworkLists>(lists)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("allowed-networks")]
    [InlineData("allowed-networks clear --everything")]
    [InlineData("update")]
    [InlineData("update a.tar.gz b.tar.gz")]
    [InlineData("rollback --force")]
    [InlineData("install a.tar.gz")]
    [InlineData("status now")]
    public void Parse_WhenTheArgumentsAreInvalid_ReturnsNull(string line)
    {
        ControlCommandLine.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Should().BeNull();
    }
}
