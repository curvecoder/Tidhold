using AwesomeAssertions;
using Tidhold.Ctl.Backups;

namespace Tidhold.Ctl.Tests;

/// <summary>What the server is told about scheduled backups that were turned off (ADR 0050).</summary>
public sealed class BackupStatusRecorderTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MarkSchedule_WhenTurnedOff_KeepsTheLastBackupAndIsKeptByTheNextOne()
    {
        using var fixture = new BackupFixture();
        await fixture.Writer.WriteAsync(Token);

        (await fixture.Status.MarkScheduleAsync(fixture.Clock.GetUtcNow(), Token)).Should().BeTrue();

        var marked = await File.ReadAllTextAsync(fixture.StatusFile, Token);
        marked.Should().Contain("\"scheduleOffAt\": \"2026-12-23").And.Contain("\"result\": \"succeeded\"");
        fixture.Clock.Advance(TimeSpan.FromDays(1));
        await fixture.Writer.WriteAsync(Token);
        (await File.ReadAllTextAsync(fixture.StatusFile, Token)).Should().Contain("\"scheduleOffAt\": \"2026-12-23", "a copy made by hand does not turn the schedule on");
        await fixture.Status.MarkScheduleAsync(offAt: null, Token);
        (await File.ReadAllTextAsync(fixture.StatusFile, Token)).Should().Contain("\"scheduleOffAt\": null");
    }

    [Fact]
    public async Task MarkSchedule_WhenNoBackupHasRun_WritesNothing()
    {
        using var fixture = new BackupFixture();

        (await fixture.Status.MarkScheduleAsync(fixture.Clock.GetUtcNow(), Token)).Should().BeTrue();

        File.Exists(fixture.StatusFile).Should().BeFalse("the server raises no alert before the first backup");
    }

    [Fact]
    public async Task MarkSchedule_WhenTheStatusIsDamaged_SaysWhichFileToRemove()
    {
        using var fixture = new BackupFixture();
        await File.WriteAllTextAsync(fixture.StatusFile, "{", Token);

        (await fixture.Status.MarkScheduleAsync(fixture.Clock.GetUtcNow(), Token)).Should().BeFalse();

        fixture.Output.ToString().Should().Contain(fixture.StatusFile);
    }
}
