using AwesomeAssertions;
using Tidhold.Ctl.Backups;

namespace Tidhold.Ctl.Tests;

/// <summary>The part of a restore that root runs: refusal, stop, the work as the service account, start and checks (ADR 0050).</summary>
public sealed class RestoreCoordinatorTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Restore_WhenTheCopyPassedItsCheck_StopsTheServerRestoresAsTheServiceAccountThenStartsAndChecksIt()
    {
        using var backups = new BackupFixture();
        using var control = new ControlFixture();
        var copy = await backups.BackUpAsync();
        var runner = new ScriptedServiceAccount(exitCode: 0);

        var restored = await Coordinator(backups, control, runner).RestoreAsync(copy, force: false, Token);

        restored.Should().BeTrue(control.Output.ToString());
        control.Service.Actions.Should().Equal(ServiceAction.Stop, ServiceAction.Start);
        runner.Calls.Should().ContainSingle().Which.Should().Equal("restore-files", copy);
    }

    [Fact]
    public async Task Restore_WhenTheCopyFailedItsCheck_RefusesBeforeStoppingTheServer()
    {
        using var backups = new BackupFixture();
        using var control = new ControlFixture();
        backups.DamageTheNextCopy(await backups.BackUpAsync());
        await backups.Writer.WriteAsync(Token);
        var failed = backups.Catalog.List()[0].Name;
        var runner = new ScriptedServiceAccount(exitCode: 0);

        var restored = await Coordinator(backups, control, runner).RestoreAsync(failed, force: false, Token);

        restored.Should().BeFalse();
        control.Service.Actions.Should().BeEmpty();
        runner.Calls.Should().BeEmpty();
        control.Output.ToString().Should().Contain("--force");
    }

    [Fact]
    public async Task Restore_WhenForced_PassesTheForceToTheServiceAccount()
    {
        using var backups = new BackupFixture();
        using var control = new ControlFixture();
        backups.DamageTheNextCopy(await backups.BackUpAsync());
        await backups.Writer.WriteAsync(Token);
        var failed = backups.Catalog.List()[0].Name;
        var runner = new ScriptedServiceAccount(exitCode: 0);

        await Coordinator(backups, control, runner).RestoreAsync(failed, force: true, Token);

        runner.Calls.Should().ContainSingle().Which.Should().Equal("restore-files", failed, "--force");
    }

    [Fact]
    public async Task Restore_WhenTheWorkOfTheServiceAccountFails_StartsTheServerAgainAndReportsTheFailure()
    {
        using var backups = new BackupFixture();
        using var control = new ControlFixture();
        var copy = await backups.BackUpAsync();

        var restored = await Coordinator(backups, control, new ScriptedServiceAccount(exitCode: 1)).RestoreAsync(copy, force: false, Token);

        restored.Should().BeFalse();
        control.Service.Actions.Should().Equal(ServiceAction.Stop, ServiceAction.Start);
    }

    // The database is the old one and files are missing: a program that synchronises would take them for deleted.
    [Fact]
    public async Task Restore_WhenItStoppedHalfWay_LeavesTheServerStoppedAndSaysWhy()
    {
        using var backups = new BackupFixture();
        using var control = new ControlFixture();
        var copy = await backups.BackUpAsync();

        var restored = await Coordinator(backups, control, new ScriptedServiceAccount(exitCode: 3)).RestoreAsync(copy, force: false, Token);

        restored.Should().BeFalse();
        control.Service.Actions.Should().Equal(ServiceAction.Stop);
        control.Output.ToString().Should().Contain("stays stopped");
    }

    [Fact]
    public async Task Restore_WhenTheStopIsReportedAsFailed_StillStartsTheServerAgain()
    {
        // systemctl got the Ctrl+C, while the service manager goes on with the stop it was asked for.
        using var backups = new BackupFixture();
        using var control = new ControlFixture();
        control.Service.Failing = ServiceAction.Stop;
        var copy = await backups.BackUpAsync();
        var runner = new ScriptedServiceAccount(exitCode: 0);

        var restored = await Coordinator(backups, control, runner).RestoreAsync(copy, force: false, Token);

        restored.Should().BeFalse();
        runner.Calls.Should().BeEmpty();
        control.Service.Actions.Should().Equal(ServiceAction.Stop, ServiceAction.Start);
    }

    [Fact]
    public async Task Restore_WhenCtrlCIsPressedOnceItHasBegun_GoesOnToItsEnd()
    {
        using var backups = new BackupFixture();
        using var control = new ControlFixture();
        using var interruption = new CancellationTokenSource();
        var copy = await backups.BackUpAsync();
        var runner = new ScriptedServiceAccount(exitCode: 0) { Meanwhile = interruption.Cancel };

        var restored = await Coordinator(backups, control, runner).RestoreAsync(copy, force: false, interruption.Token);

        restored.Should().BeTrue("the server would start on a mix of old and restored files");
        control.Service.Actions.Should().Equal(ServiceAction.Stop, ServiceAction.Start);
    }

    private static RestoreCoordinator Coordinator(BackupFixture backups, ControlFixture control, ScriptedServiceAccount runner) =>
        new(control.Layout, backups.Catalog, control.Service, control.Probe, runner, control.Output);

    private sealed class ScriptedServiceAccount(int exitCode) : IServiceAccountRunner
    {
        public List<string[]> Calls { get; } = [];

        public Action? Meanwhile { get; init; }

        public Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            Calls.Add([.. arguments]);
            Meanwhile?.Invoke();
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(exitCode);
        }
    }
}
