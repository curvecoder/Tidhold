using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Tidhold.Ctl.Tests;

public sealed partial class AdministratorRecovererTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("tidholdctl-recovery-");
    private readonly StringWriter output = new();
    private readonly RequestReadingService service = new();
    private readonly FakeTimeProvider clock = new(Now);

    private string RequestFile => Path.Combine(directory.FullName, "recover-administrator");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecoverAsync_WhenAsked_WritesTheAccountTheTokenHashAndTheExpiry(bool makeAdministrator)
    {
        var recoverer = Recoverer(new ReadyServer(isReady: true));

        var recovered = await recoverer.RecoverAsync("ana", makeAdministrator, TestContext.Current.CancellationToken);

        recovered.Should().BeTrue(output.ToString());
        service.Actions.Should().Equal(ServiceAction.Restart);
        var fields = Fields(service.RequestSeenAtRestart ?? string.Empty);
        fields["user-name"].Should().Be("ana");
        fields["make-administrator"].Should().Be(makeAdministrator ? "true" : "false");
        DateTimeOffset.Parse(fields["expires-at"], CultureInfo.InvariantCulture).Should().Be(Now.AddMinutes(30));
        var token = LinkToken().Match(output.ToString()).Groups["token"].Value;
        token.Should().NotBeEmpty(output.ToString());
        fields["token-hash"].Should().Be(Base64Url.EncodeToString(SHA256.HashData(Base64Url.DecodeFromChars(token))));
    }

    [Fact]
    public async Task RecoverAsync_WhenRunTwice_GivesAnotherToken()
    {
        var recoverer = Recoverer(new ReadyServer(isReady: true));

        await recoverer.RecoverAsync("ana", makeAdministrator: false, TestContext.Current.CancellationToken);
        var first = Fields(service.RequestSeenAtRestart ?? string.Empty)["token-hash"];
        await recoverer.RecoverAsync("ana", makeAdministrator: false, TestContext.Current.CancellationToken);

        Fields(service.RequestSeenAtRestart ?? string.Empty)["token-hash"].Should().NotBe(first);
    }

    [Fact]
    public async Task RecoverAsync_WhenAPublicAddressIsSet_PrintsTheWholeLink()
    {
        var recoverer = Recoverer(new ReadyServer(isReady: true), "https://cloud.example.org/");

        await recoverer.RecoverAsync("ana", makeAdministrator: false, TestContext.Current.CancellationToken);

        output.ToString().Should().Contain("https://cloud.example.org/#/link/");
    }

    [Fact]
    public async Task RecoverAsync_WhenNoPublicAddressIsSet_TellsWhereToPutTheAddress()
    {
        var recoverer = Recoverer(new ReadyServer(isReady: true));

        await recoverer.RecoverAsync("ana", makeAdministrator: false, TestContext.Current.CancellationToken);

        output.ToString().Should().Contain("/#/link/").And.Contain("Tidhold:Releases:PublicAddress");
    }

    [Fact]
    public async Task RecoverAsync_WhenTheServerRefusesTheRequest_FailsWithoutTheLinkAndPointsToTheLog()
    {
        service.Answer = ServerAnswer.Refuses;
        var recoverer = Recoverer(new ReadyServer(isReady: true));

        var recovered = await recoverer.RecoverAsync("ana", makeAdministrator: false, TestContext.Current.CancellationToken);

        recovered.Should().BeFalse();
        output.ToString().Should().Contain("refused").And.Contain("journalctl").And.NotContain("#/link/");
        File.Exists(RequestFile + ".refused").Should().BeFalse();
    }

    [Fact]
    public async Task RecoverAsync_WhenTheServerLeavesTheRequest_FailsWithoutTheLink()
    {
        service.Answer = ServerAnswer.Ignores;
        var recoverer = Recoverer(new ReadyServer(isReady: true));

        var recovered = await recoverer.RecoverAsync("ana", makeAdministrator: false, TestContext.Current.CancellationToken);

        recovered.Should().BeFalse();
        output.ToString().Should().Contain("did not take").And.NotContain("#/link/");
    }

    [Theory]
    [InlineData("ana\nmake-administrator=true")]
    [InlineData(" ")]
    public async Task RecoverAsync_WhenTheUserNameCannotBeOne_FailsBeforeRestarting(string userName)
    {
        var recoverer = Recoverer(new ReadyServer(isReady: true));

        var recovered = await recoverer.RecoverAsync(userName, makeAdministrator: false, TestContext.Current.CancellationToken);

        recovered.Should().BeFalse();
        service.Actions.Should().BeEmpty();
        File.Exists(RequestFile).Should().BeFalse();
    }

    public void Dispose()
    {
        output.Dispose();
        directory.Delete(recursive: true);
    }

    private static Dictionary<string, string> Fields(string request) =>
        request.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('=', 2))
            .ToDictionary(parts => parts[0], parts => parts[1], StringComparer.Ordinal);

    [GeneratedRegex("#/link/(?<token>[A-Za-z0-9_-]{1,64})", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LinkToken();

    private AdministratorRecoverer Recoverer(IServerProbe probe, string publicAddress = "")
    {
        service.RequestFile = RequestFile;
        var options = new ReleasesOptions { AdministratorRecoveryRequestFile = RequestFile, RecoveryLinkLifetime = TimeSpan.FromMinutes(30), PublicAddress = publicAddress };
        return new AdministratorRecoverer(Options.Create(options), service, probe, output, clock);
    }
}
