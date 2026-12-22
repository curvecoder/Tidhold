using AwesomeAssertions;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl.Tests;

public sealed class AllowedNetworksClearerTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("tidholdctl-networks-");
    private readonly StringWriter output = new();
    private readonly ConsumingService service = new();

    private string RequestFile => Path.Combine(directory.FullName, "clear-allowed-networks");

    [Theory]
    [InlineData("All", "administration\nsigned-in-area\n")]
    [InlineData("Administration", "administration\n")]
    [InlineData("SignedInArea", "signed-in-area\n")]
    public async Task ClearAsync_WhenAsked_WritesTheListsThenRestartsTheServer(string lists, string request)
    {
        var clearer = Clearer(new ReadyServer(isReady: true));

        var cleared = await clearer.ClearAsync(Enum.Parse<NetworkLists>(lists), TestContext.Current.CancellationToken);

        cleared.Should().BeTrue(output.ToString());
        service.Actions.Should().Equal(ServiceAction.Restart);
        service.RequestSeenAtRestart.Should().Be(request);
    }

    [Fact]
    public async Task ClearAsync_WhenARequestIsLeftFromBefore_ReplacesIt()
    {
        await File.WriteAllTextAsync(RequestFile, "something else\n", TestContext.Current.CancellationToken);
        var clearer = Clearer(new ReadyServer(isReady: true));

        await clearer.ClearAsync(NetworkLists.Administration, TestContext.Current.CancellationToken);

        service.RequestSeenAtRestart.Should().Be("administration\n");
    }

    [Fact]
    public async Task ClearAsync_WhenTheServerLeavesTheRequest_FailsAndSaysSo()
    {
        service.Consumes = false;
        var clearer = Clearer(new ReadyServer(isReady: true));

        var cleared = await clearer.ClearAsync(NetworkLists.All, TestContext.Current.CancellationToken);

        cleared.Should().BeFalse();
        output.ToString().Should().Contain("did not empty");
    }

    [Fact]
    public async Task ClearAsync_WhenTheServerIsNotReady_FailsAndSaysSo()
    {
        var clearer = Clearer(new ReadyServer(isReady: false));

        var cleared = await clearer.ClearAsync(NetworkLists.All, TestContext.Current.CancellationToken);

        cleared.Should().BeFalse();
        output.ToString().Should().Contain("/health/ready");
    }

    [Fact]
    public async Task ClearAsync_WhenTheRestartFails_FailsAndSaysWhy()
    {
        service.Failure = "systemctl answered 1.";
        var clearer = Clearer(new ReadyServer(isReady: true));

        var cleared = await clearer.ClearAsync(NetworkLists.All, TestContext.Current.CancellationToken);

        cleared.Should().BeFalse();
        output.ToString().Should().Contain("systemctl answered 1.");
    }

    [Fact]
    public async Task ClearAsync_WhenTheDataFolderIsMissing_FailsBeforeRestarting()
    {
        var clearer = new AllowedNetworksClearer(
            Options.Create(new ReleasesOptions { AllowedNetworksClearFile = Path.Combine(directory.FullName, "missing", "clear-allowed-networks") }),
            service,
            new ReadyServer(isReady: true),
            output);

        var cleared = await clearer.ClearAsync(NetworkLists.All, TestContext.Current.CancellationToken);

        cleared.Should().BeFalse();
        service.Actions.Should().BeEmpty();
    }

    public void Dispose()
    {
        output.Dispose();
        directory.Delete(recursive: true);
    }

    private AllowedNetworksClearer Clearer(IServerProbe probe)
    {
        service.RequestFile = RequestFile;
        return new AllowedNetworksClearer(Options.Create(new ReleasesOptions { AllowedNetworksClearFile = RequestFile }), service, probe, output);
    }

    /// <summary>A service manager whose restart reads the request as the server does at its start, then removes it.</summary>
    private sealed class ConsumingService : IServiceControl
    {
        public List<ServiceAction> Actions { get; } = [];

        public string RequestFile { get; set; } = string.Empty;

        public string? RequestSeenAtRestart { get; private set; }

        public bool Consumes { get; set; } = true;

        public string? Failure { get; set; }

        public async Task<string?> RunAsync(ServiceAction action, CancellationToken cancellationToken)
        {
            Actions.Add(action);
            if (Failure is not null || !File.Exists(RequestFile))
            {
                return Failure;
            }

            RequestSeenAtRestart = (await File.ReadAllTextAsync(RequestFile, cancellationToken)).ReplaceLineEndings("\n");
            if (Consumes)
            {
                File.Delete(RequestFile);
            }

            return null;
        }
    }

    private sealed class ReadyServer(bool isReady) : IServerProbe
    {
        public Task<IReadOnlyList<string>> CheckAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>(isReady ? [] : ["/health/ready answered 503."]);

        public Task<bool> IsReadyAsync(CancellationToken cancellationToken) => Task.FromResult(isReady);
    }
}
