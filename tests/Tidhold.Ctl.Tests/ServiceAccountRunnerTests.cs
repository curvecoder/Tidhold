using AwesomeAssertions;
using Microsoft.Extensions.Options;
using Tidhold.Ctl.Backups;

namespace Tidhold.Ctl.Tests;

/// <summary>
/// The work root hands to the service account reads data that account controls, so it must not reach root's terminal,
/// where it could push keystrokes (ADR 0050).
/// </summary>
public sealed class ServiceAccountRunnerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void StartInfoOf_WhenBuilt_GivesTheChildNoStreamOfTheTerminal()
    {
        var start = ServiceAccountRunner.StartInfoOf(["/usr/sbin/runuser", "-u", "tidhold", "--"], "/opt/tidhold/bin/tidholdctl", ["backup"]);

        new { start.RedirectStandardInput, start.RedirectStandardOutput, start.RedirectStandardError, start.UseShellExecute }
            .Should().BeEquivalentTo(new { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false });
        start.ArgumentList.Should().Equal("-u", "tidhold", "--", "/opt/tidhold/bin/tidholdctl", "backup");
    }

    [Fact]
    public async Task RunAsync_WhenTheChildWritesLines_CopiesThemToTheOutputAndGivesItNoTerminal()
    {
        if (!OperatingSystem.IsLinux())
        {
            // The command below is a POSIX shell script. Only Linux runs tidholdctl as root.
            return;
        }

        const string Script = "echo printed; echo complained >&2; if [ -t 0 ] || [ -t 1 ] || [ -t 2 ]; then echo terminal; else echo no-terminal; fi; read line || echo input-closed; exit 3";
        var options = Options.Create(new BackupsOptions { ServiceAccountCommand = ["/bin/sh", "-c", Script, "sh"] });
        using var output = new StringWriter();

        var exitCode = await new ServiceAccountRunner(options, output).RunAsync(["backup"], Token);

        exitCode.Should().Be(3);
        output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Should().Contain(["printed", "complained", "no-terminal", "input-closed"]).And.NotContain("terminal");
    }
}
