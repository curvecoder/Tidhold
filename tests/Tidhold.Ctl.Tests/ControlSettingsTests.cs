using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl.Tests;

public sealed class ControlSettingsTests
{
    [Theory]
    [InlineData("Tidhold:Releases:InstallDirectory", "opt/tidhold")]
    [InlineData("Tidhold:Releases:ServerAddress", "127.0.0.1:5000")]
    [InlineData("Tidhold:Releases:ReadyTimeout", "00:00:00")]
    [InlineData("Tidhold:Releases:ReleasesToKeep", "-1")]
    [InlineData("Tidhold:Releases:MaximumArchiveSize", "0")]
    [InlineData("Tidhold:Releases:RestartCommand:0", "systemctl")]
    [InlineData("Tidhold:Releases:DatabaseFile", "tidhold.db")]
    [InlineData("Tidhold:Releases:ServerSettingsFile", "tidhold.json")]
    [InlineData("Tidhold:Releases:AllowedNetworksClearFile", "clear-allowed-networks")]
    [InlineData("Tidhold:Releases:LockdownRequestFile", "lockdown")]
    [InlineData("Tidhold:Releases:AdministratorRecoveryRequestFile", "recover-administrator")]
    [InlineData("Tidhold:Releases:RecoveryLinkLifetime", "00:00:00")]
    [InlineData("Tidhold:Releases:RecoveryLinkLifetime", "1.00:00:01")]
    [InlineData("Tidhold:Releases:PublicAddress", "cloud.example.org")]
    public void Read_WhenASettingIsInvalid_StopsAndNamesIt(string key, string value)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(Valid().Where(setting => !string.Equals(setting.Key, key, StringComparison.Ordinal)).Append(new(key, value))).Build();

        var read = () => ControlServices.Build(configuration, TextWriter.Null).GetRequiredService<IOptions<ReleasesOptions>>().Value;

        read.Should().Throw<OptionsValidationException>().Which.Message.Should().Contain(key.Replace(":0", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void Read_WhenTheSettingsAreValid_BuildsTheDeployer()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(Valid()).Build();

        var deployer = ControlServices.Build(configuration, TextWriter.Null).GetService<ReleaseDeployer>();

        deployer.Should().NotBeNull();
    }

    private static IEnumerable<KeyValuePair<string, string?>> Valid() =>
    [
        new("Tidhold:Releases:InstallDirectory", Path.GetTempPath()),
        new("Tidhold:Releases:DatabaseFile", Path.Combine(Path.GetTempPath(), "tidhold.db")),
        new("Tidhold:Releases:BackupDirectory", Path.GetTempPath()),
        new("Tidhold:Releases:AllowedNetworksClearFile", Path.Combine(Path.GetTempPath(), "clear-allowed-networks")),
        new("Tidhold:Releases:LockdownRequestFile", Path.Combine(Path.GetTempPath(), "lockdown")),
        new("Tidhold:Releases:AdministratorRecoveryRequestFile", Path.Combine(Path.GetTempPath(), "recover-administrator")),
        new("Tidhold:Releases:ServerSettingsFile", Path.Combine(Path.GetTempPath(), "missing-tidhold.json")),
        new("Tidhold:Releases:RestartCommand:0", Path.Combine(Path.GetTempPath(), "systemctl")),
        new("Tidhold:Releases:StopCommand:0", Path.Combine(Path.GetTempPath(), "systemctl")),
        new("Tidhold:Releases:StartCommand:0", Path.Combine(Path.GetTempPath(), "systemctl")),
    ];
}
