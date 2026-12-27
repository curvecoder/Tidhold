using AwesomeAssertions;

namespace Tidhold.Ctl.Tests;

public sealed class ControlCommandLineTests
{
    [Theory]
    [InlineData("update /tmp/tidhold-1.0.0.tar.gz", "Update", "/tmp/tidhold-1.0.0.tar.gz", false)]
    [InlineData("update", "Update", null, false)]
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

    [Fact]
    public void Parse_WhenTheScriptAsksAboutAVersion_ReturnsTheCommand() =>
        ControlCommandLine.Parse(["can-update-to", "1.2.0"]).Should().Be(new ControlCommand(ControlVerb.CanUpdateTo, null, RestoreDatabase: false, Version: "1.2.0"));

    [Theory]
    [InlineData("lockdown", "Lockdown")]
    [InlineData("lockdown --lift", "LiftLockdown")]
    public void Parse_WhenLockdownIsAsked_ReturnsTheCommand(string line, string verb)
    {
        var command = ControlCommandLine.Parse(line.Split(' '));

        command.Should().Be(new ControlCommand(Enum.Parse<ControlVerb>(verb), null, RestoreDatabase: false));
    }

    [Theory]
    [InlineData("recover-admin ana", false)]
    [InlineData("recover-admin ana --make-administrator", true)]
    public void Parse_WhenAnAdministratorIsRecovered_NamesTheAccount(string line, bool makeAdministrator)
    {
        var command = ControlCommandLine.Parse(line.Split(' '));

        command.Should().Be(new ControlCommand(ControlVerb.RecoverAdministrator, null, RestoreDatabase: false, UserName: "ana", MakeAdministrator: makeAdministrator));
    }

    [Theory]
    [InlineData("")]
    [InlineData("lockdown --now")]
    [InlineData("lockdown --lift --now")]
    [InlineData("recover-admin")]
    [InlineData("recover-admin --make-administrator")]
    [InlineData("recover-admin ana bob")]
    [InlineData("allowed-networks")]
    [InlineData("allowed-networks clear --everything")]
    [InlineData("update --allow-downgrade")]
    [InlineData("can-update-to")]
    [InlineData("can-update-to 1.0.0 2.0.0")]
    [InlineData("update a.tar.gz b.tar.gz")]
    [InlineData("rollback --force")]
    [InlineData("install a.tar.gz")]
    [InlineData("status now")]
    [InlineData("backup now")]
    [InlineData("backup --list --enable")]
    [InlineData("restore")]
    [InlineData("restore 20261223-033000 --now")]
    [InlineData("restore-files")]
    public void Parse_WhenTheArgumentsAreInvalid_ReturnsNull(string line)
    {
        ControlCommandLine.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Should().BeNull();
    }

    [Theory]
    [InlineData("backup", "Backup")]
    [InlineData("backup --list", "ListBackups")]
    [InlineData("backups", "ListBackups")]
    [InlineData("backup --enable", "EnableBackups")]
    [InlineData("backup --disable", "DisableBackups")]
    public void Parse_WhenABackupCommandIsGiven_ReturnsIt(string line, string verb)
    {
        var command = ControlCommandLine.Parse(line.Split(' '));

        command.Should().BeEquivalentTo(new { Verb = Enum.Parse<ControlVerb>(verb), Copy = (string?)null, Force = false });
    }

    [Theory]
    [InlineData("restore 20261223-033000", "Restore", false)]
    [InlineData("restore 20261223-033000 --force", "Restore", true)]
    [InlineData("restore-files 20261223-033000", "RestoreFiles", false)]
    [InlineData("restore-files 20261223-033000 --force", "RestoreFiles", true)]
    public void Parse_WhenACopyIsRestored_NamesItAndTheForce(string line, string verb, bool force)
    {
        var command = ControlCommandLine.Parse(line.Split(' '));

        command.Should().Be(new ControlCommand(Enum.Parse<ControlVerb>(verb), null, RestoreDatabase: false, Copy: "20261223-033000", Force: force));
    }

    [Theory]
    [InlineData("import-nextcloud https://cloud.example.org ana", "ImportNextcloud", null, false)]
    [InlineData("import-nextcloud https://cloud.example.org ana --into ana.martin", "ImportNextcloud", "ana.martin", false)]
    [InlineData("import-nextcloud http://192.168.1.20 ana --allow-http", "ImportNextcloud", null, true)]
    [InlineData("import-nextcloud http://192.168.1.20 ana --allow-http --into ana.martin", "ImportNextcloud", "ana.martin", true)]
    [InlineData("import-nextcloud-files http://192.168.1.20 ana --into ana.martin --allow-http", "ImportNextcloudFiles", "ana.martin", true)]
    public void Parse_WhenANextcloudAccountIsImported_NamesTheServerTheAccountAndTheTarget(string line, string verb, string? into, bool allowHttp)
    {
        var arguments = line.Split(' ');

        var command = ControlCommandLine.Parse(arguments);

        command.Should().Be(new ControlCommand(
            Enum.Parse<ControlVerb>(verb), null, RestoreDatabase: false, UserName: "ana", Address: arguments[1], Into: into, AllowHttp: allowHttp));
    }

    [Theory]
    [InlineData("import-nextcloud")]
    [InlineData("import-nextcloud https://cloud.example.org")]
    [InlineData("import-nextcloud https://cloud.example.org ana --into")]
    [InlineData("import-nextcloud https://cloud.example.org ana --into --allow-http")]
    [InlineData("import-nextcloud https://cloud.example.org ana --allow-http --allow-http")]
    [InlineData("import-nextcloud https://cloud.example.org ana --password secret")]
    [InlineData("import-nextcloud --allow-http https://cloud.example.org ana")]
    public void Parse_WhenANextcloudImportIsIncomplete_ReturnsNull(string line)
    {
        ControlCommandLine.Parse(line.Split(' ')).Should().BeNull();
    }
}
