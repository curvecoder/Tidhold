using AwesomeAssertions;
using Tidhold.Ctl.Backups;

namespace Tidhold.Ctl.Tests;

/// <summary>backup --enable and --disable: the timer runs only once a destination is set (ADR 0050).</summary>
public sealed class BackupSchedulerTests
{
    private readonly RecordingAccount _account = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Enable_WhenNoDestinationIsSet_RefusesAndRunsNothing()
    {
        using var fixture = new BackupFixture(destination: string.Empty);
        var commands = new RecordingCommands();

        var enabled = await new BackupScheduler(fixture.Backups, commands, _account, fixture.Output).EnableAsync(Token);

        enabled.Should().BeFalse();
        commands.Run.Should().BeEmpty();
        fixture.Output.ToString().Should().Contain("Tidhold:Backups:Destination");
    }

    [Fact]
    public async Task Enable_WhenTheDestinationFolderDoesNotExist_SaysHowToCreateItForTheServiceAccount()
    {
        using var fixture = new BackupFixture(destination: Path.Combine(Path.GetTempPath(), "tidhold-no-such-disk", "tidhold"));
        var commands = new RecordingCommands();

        var enabled = await new BackupScheduler(fixture.Backups, commands, _account, fixture.Output).EnableAsync(Token);

        enabled.Should().BeFalse();
        commands.Run.Should().BeEmpty();
        fixture.Output.ToString().Should().Contain("install -d -m 700 -o tidhold -g tidhold");
    }

    [Fact]
    public async Task Enable_WhenADestinationIsSet_WritesTheScheduleAndTheDestinationThenStartsTheTimer()
    {
        using var fixture = new BackupFixture();
        var commands = new RecordingCommands();

        var enabled = await new BackupScheduler(fixture.Backups, commands, _account, fixture.Output).EnableAsync(Token);

        enabled.Should().BeTrue(fixture.Output.ToString());
        var systemd = fixture.Backups.Value.SystemdDirectory;
        (await File.ReadAllTextAsync(Path.Combine(systemd, "tidhold-backup.timer.d", "schedule.conf"), Token)).Should().Be("[Timer]\nOnCalendar=\nOnCalendar=*-*-* 03:30:00\n");
        (await File.ReadAllTextAsync(Path.Combine(systemd, "tidhold-backup.service.d", "destination.conf"), Token)).Should().Be($"[Service]\nReadWritePaths=-{fixture.Destination}\n");
        commands.Run.Should().Equal(
            $"{fixture.Backups.Value.SystemctlPath} daemon-reload",
            $"{fixture.Backups.Value.SystemctlPath} enable --now tidhold-backup.timer");
        _account.Run.Should().Equal("backup --schedule-on");
    }

    [Fact]
    public async Task Disable_WhenAsked_StopsTheTimer()
    {
        using var fixture = new BackupFixture();
        var commands = new RecordingCommands();

        var disabled = await new BackupScheduler(fixture.Backups, commands, _account, fixture.Output).DisableAsync(Token);

        disabled.Should().BeTrue();
        commands.Run.Should().Equal($"{fixture.Backups.Value.SystemctlPath} disable --now tidhold-backup.timer");
        _account.Run.Should().Equal("backup --schedule-off");
    }

    [Fact]
    public async Task Disable_WhenTheServerCannotBeTold_SaysSo()
    {
        using var fixture = new BackupFixture();
        _account.ExitCode = 1;

        var disabled = await new BackupScheduler(fixture.Backups, new RecordingCommands(), _account, fixture.Output).DisableAsync(Token);

        disabled.Should().BeFalse();
        fixture.Output.ToString().Should().Contain("Scheduled backups are off").And.Contain("may still raise an alert");
    }

    [Fact]
    public async Task Enable_WhenTheServiceManagerFails_ReportsIt()
    {
        using var fixture = new BackupFixture();
        var commands = new RecordingCommands { Failure = "Unit tidhold-backup.timer not found." };

        var enabled = await new BackupScheduler(fixture.Backups, commands, _account, fixture.Output).EnableAsync(Token);

        enabled.Should().BeFalse();
        fixture.Output.ToString().Should().Contain("Unit tidhold-backup.timer not found.");
    }

    private sealed class RecordingAccount : IServiceAccountRunner
    {
        public List<string> Run { get; } = [];

        public int ExitCode { get; set; }

        public Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            Run.Add(string.Join(' ', arguments));
            return Task.FromResult(ExitCode);
        }
    }

    private sealed class RecordingCommands : ICommandRunner
    {
        public List<string> Run { get; } = [];

        public string? Failure { get; init; }

        public Task<string?> RunAsync(IReadOnlyList<string> command, CancellationToken cancellationToken)
        {
            Run.Add(string.Join(' ', command));
            return Task.FromResult(Failure);
        }
    }
}
