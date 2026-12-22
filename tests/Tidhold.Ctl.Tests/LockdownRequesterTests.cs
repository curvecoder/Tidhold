using AwesomeAssertions;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl.Tests;

public sealed class LockdownRequesterTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("tidholdctl-lockdown-");
    private readonly StringWriter output = new();
    private readonly RequestReadingService service = new();

    private string RequestFile => Path.Combine(directory.FullName, "lockdown");

    [Theory]
    [InlineData(true, "start\n")]
    [InlineData(false, "lift\n")]
    public async Task RequestAsync_WhenAsked_WritesTheRequestThenRestartsTheServer(bool start, string request)
    {
        var requester = Requester(new ReadyServer(isReady: true));

        var applied = await requester.RequestAsync(start, TestContext.Current.CancellationToken);

        applied.Should().BeTrue(output.ToString());
        service.Actions.Should().Equal(ServiceAction.Restart);
        service.RequestSeenAtRestart.Should().Be(request);
        File.Exists(RequestFile).Should().BeFalse();
    }

    [Fact]
    public async Task RequestAsync_WhenWritten_LeavesARequestOnlyRootCanChange()
    {
        // The server refuses a request that its own account, its group or anyone else could have written (ADR 0040).
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var requester = Requester(new ReadyServer(isReady: true));

        await requester.RequestAsync(start: true, TestContext.Current.CancellationToken);

        service.ModeSeenAtRestart.Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
    }

    [Fact]
    public async Task RequestAsync_WhenTheServerStartsTheLockdown_SaysWhatItDid()
    {
        var requester = Requester(new ReadyServer(isReady: true));

        await requester.RequestAsync(start: true, TestContext.Current.CancellationToken);

        output.ToString().Should().Contain("signed out").And.Contain("tidholdctl lockdown --lift");
    }

    [Fact]
    public async Task RequestAsync_WhenTheServerLeavesTheRequest_FailsAndSaysSo()
    {
        service.Answer = ServerAnswer.Ignores;
        var requester = Requester(new ReadyServer(isReady: true));

        var applied = await requester.RequestAsync(start: true, TestContext.Current.CancellationToken);

        applied.Should().BeFalse();
        output.ToString().Should().Contain("did not take").And.Contain(RequestFile);
    }

    [Fact]
    public async Task RequestAsync_WhenTheServerIsNotReady_FailsAndSaysSo()
    {
        var requester = Requester(new ReadyServer(isReady: false));

        var applied = await requester.RequestAsync(start: true, TestContext.Current.CancellationToken);

        applied.Should().BeFalse();
        output.ToString().Should().Contain("/health/ready");
    }

    public void Dispose()
    {
        output.Dispose();
        directory.Delete(recursive: true);
    }

    private LockdownRequester Requester(IServerProbe probe)
    {
        service.RequestFile = RequestFile;
        return new LockdownRequester(Options.Create(new ReleasesOptions { LockdownRequestFile = RequestFile }), service, probe, output);
    }
}
