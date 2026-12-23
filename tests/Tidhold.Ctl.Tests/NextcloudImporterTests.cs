using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AwesomeAssertions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Ctl.Nextcloud;

namespace Tidhold.Ctl.Tests;

/// <summary>The part of <c>tidholdctl import-nextcloud</c> that runs as root: the request it leaves for the server (ADR 0052).</summary>
public sealed class NextcloudImporterTests : IDisposable
{
    private const string Calendar = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nEND:VCALENDAR\r\n";
    private const string Card = "BEGIN:VCARD\r\nVERSION:3.0\r\nUID:ben\r\nFN:Ben\r\nEND:VCARD\r\n";
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("tidholdctl-nextcloud-");
    private readonly StringWriter output = new();
    private readonly RequestReadingService service = new();
    private readonly FakeNextcloud nextcloud = new();

    public NextcloudImporterTests()
    {
        service.RequestFile = RequestFile;
        nextcloud.Calendars["personal"] = ("Personal", "#0082C9", "principals/users/ana/", Calendar);
        nextcloud.AddressBooks["contacts"] = ("Contacts", "principals/users/ana/", Card);
    }

    private string RequestFile => Path.Combine(directory.FullName, "import-nextcloud");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RequestAsync_WhenTheServerTakesIt_WritesTheAccountItsCollectionsAndTheTokenHash()
    {
        var token = await Importer().RequestAsync(Server(), into: null, Token);

        token.Should().NotBeNull(output.ToString());
        service.Actions.Should().Equal(ServiceAction.Restart);
        var lines = Lines(service.RequestSeenAtRestart);
        Field(lines, "user-name").Should().Be("ana");
        Text(Field(lines, "display-name")).Should().Be("Ana Martin");
        Text(Field(lines, "email")).Should().Be("ana@example.org");
        DateTimeOffset.Parse(Field(lines, "expires-at"), CultureInfo.InvariantCulture).Should().Be(Now.AddDays(7));
        Field(lines, "token-hash").Should().Be(Base64Url.EncodeToString(SHA256.HashData(Base64Url.DecodeFromChars(token))));
        Field(lines, "calendar").Split(',').Select(Text).Should().Equal("Personal", "#0082C9", Calendar);
        Field(lines, "address-book").Split(',').Select(Text).Should().Equal("Contacts", Card);
    }

    [Fact]
    public async Task RequestAsync_WhenAnotherNameIsGiven_FillsThatAccount()
    {
        await Importer().RequestAsync(Server(), into: "ana.martin", Token);

        Field(Lines(service.RequestSeenAtRestart), "user-name").Should().Be("ana.martin");
    }

    [Fact]
    public async Task RequestAsync_WhenTheServerRefusesIt_GivesNoToken()
    {
        service.Answer = ServerAnswer.Refuses;

        var token = await Importer().RequestAsync(Server(), into: null, Token);

        token.Should().BeNull();
        output.ToString().Should().Contain("journalctl");
    }

    [Fact]
    public async Task RequestAsync_WhenAnExportWouldPassTheLimit_LeavesItOutAndSaysSo()
    {
        nextcloud.Calendars["big"] = ("Archive", string.Empty, "principals/users/ana/", Calendar + new string('X', 4000));

        var token = await Importer(maximumRequestBytes: 2000).RequestAsync(Server(), into: null, Token);

        token.Should().NotBeNull(output.ToString());
        Lines(service.RequestSeenAtRestart).Where(line => line.StartsWith("calendar=", StringComparison.Ordinal))
            .Select(line => Text(line["calendar=".Length..].Split(',')[0])).Should().Equal("Personal");
        output.ToString().Should().Contain("Archive").And.Contain("Tidhold:Migration:MaximumRequestBytes");
    }

    [Fact]
    public async Task RequestAsync_WhenAnOldResultIsLeft_DeletesItBeforeAsking()
    {
        await File.WriteAllTextAsync(RequestFile + ".result", "account=created\n", Token);
        service.Answer = ServerAnswer.Ignores;

        await Importer().RequestAsync(Server(), into: null, Token);

        File.Exists(RequestFile + ".result").Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("ana\nmake-administrator=true")]
    public async Task RequestAsync_WhenTheNameIsNotAUserName_AsksNothing(string into)
    {
        var token = await Importer().RequestAsync(Server(), into, Token);

        token.Should().BeNull();
        service.Actions.Should().BeEmpty();
    }

    [Fact]
    public async Task RequestAsync_WhenThePasswordIsWrong_AsksNothing()
    {
        var token = await Importer().RequestAsync(Server(password: "wrong"), into: null, Token);

        token.Should().BeNull();
        service.Actions.Should().BeEmpty();
        output.ToString().Should().Contain("app password");
    }

    [Fact]
    public async Task RequestAsync_WhenNextcloudAnswersForAnotherAccount_AsksNothing()
    {
        using var other = new FakeNextcloud { AccountId = "admin", LoginName = "ana" };

        var token = await Importer(nextcloudServer: other).RequestAsync(Server(), into: null, Token);

        token.Should().BeNull();
        service.Actions.Should().BeEmpty();
        output.ToString().Should().Contain("admin").And.Contain("Nothing was imported");
    }

    [Fact]
    public async Task RequestAsync_WhenTheNameIsTypedInAnotherCase_FillsTheAccountTyped()
    {
        using var sameAccount = new FakeNextcloud { LoginName = "Ana" };

        await Importer(nextcloudServer: sameAccount).RequestAsync(Server(userName: "Ana"), into: null, Token);

        Field(Lines(service.RequestSeenAtRestart), "user-name").Should().Be("ana");
    }

    public void Dispose()
    {
        output.Dispose();
        nextcloud.Dispose();
        directory.Delete(recursive: true);
    }

    private NextcloudImporter Importer(long maximumRequestBytes = 67_108_864, FakeNextcloud? nextcloudServer = null)
    {
        var options = Options.Create(new MigrationOptions
        {
            NextcloudImportRequestFile = RequestFile,
            MaximumRequestBytes = maximumRequestBytes,
            InvitationLinkLifetime = TimeSpan.FromDays(7),
        });
        return new NextcloudImporter(options, service, new ReadyServer(isReady: true), output, new FakeTimeProvider(Now), new NextcloudClientFactory(options, nextcloudServer ?? nextcloud));
    }

    private static NextcloudServer Server(string password = FakeNextcloud.Password, string userName = "ana") => new(new Uri("https://cloud.example.org/"), userName, password);

    private static string[] Lines(string? request) => (request ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static string Field(string[] lines, string name) =>
        lines.Single(line => line.StartsWith(name + "=", StringComparison.Ordinal))[(name.Length + 1)..];

    private static string Text(string base64Url) => Encoding.UTF8.GetString(Base64Url.DecodeFromChars(base64Url));
}
