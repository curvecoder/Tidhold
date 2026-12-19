using AwesomeAssertions;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl.Tests;

public sealed class CommandServiceControlTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Run_WhenTheCommandSucceeds_ReportsNoProblem()
    {
        var problem = await Control(Shell("exit 0")).RunAsync(ServiceAction.Restart, Token);

        problem.Should().BeNull();
    }

    [Fact]
    public async Task Run_WhenTheCommandFails_ReportsItsExitCodeAndOutput()
    {
        var problem = await Control(Shell("echo unit not found 1>&2 && exit 5")).RunAsync(ServiceAction.Restart, Token);

        problem.Should().Contain("5").And.Contain("unit not found");
    }

    [Fact]
    public async Task Run_WhenTheProgramDoesNotExist_ReportsIt()
    {
        var problem = await Control(["/no/such/program"]).RunAsync(ServiceAction.Restart, Token);

        problem.Should().Contain("/no/such/program");
    }

    [Fact]
    public async Task Run_WhenTheCommandTakesTooLong_StopsItAndReportsIt()
    {
        var problem = await Control(OperatingSystem.IsWindows() ? ["ping", "-n", "30", "127.0.0.1"] : ["sleep", "30"], TimeSpan.FromMilliseconds(500)).RunAsync(ServiceAction.Restart, Token);

        problem.Should().Contain("00:00:00.5");
    }

    private static string[] Shell(string script) => OperatingSystem.IsWindows() ? ["cmd.exe", "/c", script] : ["sh", "-c", script];

    private static CommandServiceControl Control(string[] restart, TimeSpan? timeout = null) =>
        new(Options.Create(new ReleasesOptions { RestartCommand = restart, CommandTimeout = timeout ?? TimeSpan.FromSeconds(30) }));
}
