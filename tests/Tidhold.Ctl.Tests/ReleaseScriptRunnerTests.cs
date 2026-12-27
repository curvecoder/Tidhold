using AwesomeAssertions;

namespace Tidhold.Ctl.Tests;

/// <summary><c>tidholdctl update</c> without an archive runs the script of the installed release (ADR 0064).</summary>
public sealed class ReleaseScriptRunnerTests : IDisposable
{
    private readonly ControlFixture _control = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ReleaseScriptRunner Runner => new(_control.Layout, _control.Output);

    public void Dispose() => _control.Dispose();

    [Fact]
    public async Task RunAsync_WhenNoReleaseIsInstalled_SaysHowToInstallOne()
    {
        (await Runner.RunAsync(Token)).Should().Be(2);

        _control.Output.ToString().Should().Contain("No release is installed");
    }

    [Fact]
    public async Task RunAsync_WhenTheReleaseHasNoScript_AsksForTheArchive()
    {
        await _control.InstallAsync("1.0.0");

        (await Runner.RunAsync(Token)).Should().Be(2);

        _control.Output.ToString().Should().Contain("get-tidhold.sh").And.Contain("tidholdctl update <archive>");
    }

    [Fact]
    public void StartInfoOf_WhenBuilt_KeepsTheTerminalForTheQuestionOfTheScript()
    {
        var start = ReleaseScriptRunner.StartInfoOf("/opt/tidhold/releases/1.0.0/deploy/get-tidhold.sh");

        start.FileName.Should().Be("/bin/sh");
        start.ArgumentList.Should().Equal("/opt/tidhold/releases/1.0.0/deploy/get-tidhold.sh", "--use-release-script");
        new { start.RedirectStandardInput, start.RedirectStandardOutput, start.RedirectStandardError, start.UseShellExecute }
            .Should().BeEquivalentTo(new { RedirectStandardInput = false, RedirectStandardOutput = false, RedirectStandardError = false, UseShellExecute = false });
    }

    [Fact]
    public async Task RunAsync_WhenTheScriptEnds_ReturnsItsExitCode()
    {
        if (!OperatingSystem.IsLinux())
        {
            // The script is a POSIX shell script, and only Linux runs it.
            return;
        }

        await _control.InstallAsync("1.0.0", "1.1.0");
        await WriteScriptAsync("1.0.0", "exit 3");
        await WriteScriptAsync("1.1.0", "[ \"$1\" = --use-release-script ] && exit 5");

        (await Runner.RunAsync(Token)).Should().Be(5, "the script of the current release runs");
    }

    [Theory]
    [InlineData("1.3.0", null)]
    [InlineData("1.2.0", "already running")]
    [InlineData("1.1.0", "use rollback")]
    [InlineData("1.0.5", "older than the running release")]
    [InlineData("1.2.0-rc.1", "older than the running release")]
    [InlineData("../1.3.0", "is not a release version")]
    public async Task FindRefusal_WhenAVersionIsAsked_AnswersAsTheUpdateWould(string version, string? expected)
    {
        await _control.InstallAsync("1.1.0", "1.2.0");

        var refusal = _control.Layout.FindRefusal(version);

        (refusal?.Contains(expected ?? "nothing", StringComparison.Ordinal) ?? expected is null).Should().BeTrue(refusal ?? "it was accepted");
    }

    private Task WriteScriptAsync(string version, string text)
    {
        var deploy = Directory.CreateDirectory(Path.Combine(_control.Layout.ReleasesDirectory, version, "deploy"));
        return File.WriteAllTextAsync(Path.Combine(deploy.FullName, "get-tidhold.sh"), text + "\n", Token);
    }
}
