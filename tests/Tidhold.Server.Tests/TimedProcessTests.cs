using System.Diagnostics;
using AwesomeAssertions;
using Tidhold.Server.Previews;

namespace Tidhold.Server.Tests;

/// <summary>A helper program that takes too long is stopped, and has ended when its work folder is read and removed.</summary>
public sealed class TimedProcessTests
{
    [Fact]
    public async Task RunAsync_WhenTheProgramTakesTooLong_ReturnsOnceItHasEnded()
    {
        var token = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory("tidhold-timed-");
        var start = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("ping") { ArgumentList = { "-n", "60", "127.0.0.1" }, WorkingDirectory = folder.FullName }
            : new ProcessStartInfo("sleep") { ArgumentList = { "60" }, WorkingDirectory = folder.FullName };

        var outcome = await TimedProcess.RunAsync(start, TimeSpan.FromMilliseconds(300), token);

        outcome.State.Should().Be(TimedProcessState.TimedOut);

        // Windows refuses to delete the working folder of a program that still runs.
        folder.Invoking(entry => entry.Delete(recursive: true)).Should().NotThrow();
    }
}
