using System.Text.Json;
using AwesomeAssertions;

namespace Tidhold.Architecture.Tests;

/// <summary>
/// The backup units shipped in deploy/systemd (ADR 0050): the service keeps the restrictions of the server, without the
/// network and the namespaces the server needs for its sandboxes, and the timer starts on the schedule of the settings.
/// </summary>
public sealed class BackupUnitTests
{
    private static readonly IReadOnlyList<string> Service = File.ReadAllLines(Path.Combine(SolutionDirectory.Path, "deploy", "systemd", "tidhold-backup.service"));
    private static readonly IReadOnlyList<string> Timer = File.ReadAllLines(Path.Combine(SolutionDirectory.Path, "deploy", "systemd", "tidhold-backup.timer"));

    [Theory]
    [InlineData("User", "tidhold")]
    [InlineData("Group", "tidhold")]
    [InlineData("ProtectSystem", "strict")]
    [InlineData("NoNewPrivileges", "true")]
    [InlineData("PrivateNetwork", "true")]
    [InlineData("IPAddressDeny", "any")]
    [InlineData("RestrictAddressFamilies", "AF_UNIX")]
    [InlineData("RestrictNamespaces", "true")]
    [InlineData("CapabilityBoundingSet", "")]
    [InlineData("ReadWritePaths", "/var/lib/tidhold")]
    [InlineData("UMask", "0077")]
    public void Service_WhenShipped_KeepsItsRestriction(string key, string value)
    {
        Values(Service, key).Should().ContainSingle().Which.Should().Be(value);
    }

    [Fact]
    public void Service_WhenShipped_DeniesMountCallsAndKeepsTheIpcOfTheServer()
    {
        Values(Service, "SystemCallFilter").Should().Equal("@system-service", "~@clock @cpu-emulation @debug @module @mount @obsolete @raw-io @reboot @swap");
        Values(Service, "RemoveIPC").Should().BeEmpty("the server runs under the same account, and its shared memory would go");
    }

    [Fact]
    public void Timer_WhenShipped_RunsOnTheScheduleOfTheSettings()
    {
        using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionDirectory.Path, "src", "Tidhold.Ctl", "tidholdctl.json")));
        var schedule = settings.RootElement.GetProperty("Tidhold").GetProperty("Backups").GetProperty("Schedule").GetString();

        Values(Timer, "OnCalendar").Should().Equal(schedule);
        Values(Timer, "Unit").Should().Equal("tidhold-backup.service");
    }

    private static List<string> Values(IReadOnlyList<string> lines, string key) =>
    [
        .. lines.Where(line => line.StartsWith(key + "=", StringComparison.Ordinal)).Select(line => line[(key.Length + 1)..]),
    ];
}
