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
        await backups.BackUpAsync();
        backups.Linker.Corruption = "damaged";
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
        await backups.BackUpAsync();
        backups.Linker.Corruption = "damaged";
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

    private static RestoreCoordinator Coordinator(BackupFixture backups, ControlFixture control, ScriptedServiceAccount runner) =>
        new(control.Layout, backups.Catalog, control.Service, control.Probe, runner, control.Output);

    private sealed class ScriptedServiceAccount(int exitCode) : IServiceAccountRunner
    {
        public List<string[]> Calls { get; } = [];

        public Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            Calls.Add([.. arguments]);
            return Task.FromResult(exitCode);
        }
    }
}
