using System.Net;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Tidhold.Server.Security;

namespace Tidhold.Server.Tests;

/// <summary>Checks the shipped fail2ban filter against the lines the server writes, since fail2ban itself does not run on the build machine.</summary>
public sealed class Fail2BanFilterTests
{
    private const int MaximumPathLength = 256;

    private static readonly DateTimeOffset Timestamp = new(2026, 12, 19, 8, 30, 5, TimeSpan.Zero);

    // Kinds that anyone can cause in a visitor's browser, from another site, are logged but must never lead to a ban (ADR 0010).
    // A setting changed by an administrator is a record of who did what, never a sign of abuse (ADR 0037). An automatic ban
    // follows failures fail2ban has already counted, so counting the ban too would count them twice (ADR 0039). The lockdown and
    // the recovery of an administrator are records of what the operator did (ADR 0040).
    private static readonly string[] LoggedOnlyKinds =
    [
        nameof(SecurityEventKind.PublicLinkNotFound), nameof(SecurityEventKind.SettingChanged),
        nameof(SecurityEventKind.AllowedNetworksChanged), nameof(SecurityEventKind.AddressBanned),
        nameof(SecurityEventKind.AutomaticBanLimitReached), nameof(SecurityEventKind.LockdownStarted), nameof(SecurityEventKind.LockdownLifted),
        nameof(SecurityEventKind.AdministratorRecoveryRequested), nameof(SecurityEventKind.AdministratorRecoveryUsed),
    ];

    // Names rather than values: the enum is internal to the server and cannot appear in a public test signature.
    public static TheoryData<string> BannableKinds => new(Enum.GetNames<SecurityEventKind>().Except(LoggedOnlyKinds, StringComparer.Ordinal));

    public static TheoryData<string> LoggedOnly => new(LoggedOnlyKinds);

    [Theory]
    [MemberData(nameof(BannableKinds))]
    public void FailRegex_WhenServerWritesEvent_ExtractsTheClientAddress(string kindName)
    {
        var kind = Enum.Parse<SecurityEventKind>(kindName);
        var line = SecurityEventFormatter.Format(new SecurityEvent(kind, IPAddress.Parse("203.0.113.7"), "/x"), Timestamp, MaximumPathLength);

        var match = LoadFailRegex().Match(line);

        match.Success.Should().BeTrue($"the filter must match: {line}");
        match.Groups["host"].Value.Should().Be("203.0.113.7");
    }

    [Theory]
    [MemberData(nameof(LoggedOnly))]
    public void FailRegex_WhenTheEventIsLoggedOnly_DoesNotMatch(string kindName)
    {
        var line = SecurityEventFormatter.Format(new SecurityEvent(Enum.Parse<SecurityEventKind>(kindName), IPAddress.Parse("203.0.113.7"), "/x"), Timestamp, MaximumPathLength);

        LoadFailRegex().IsMatch(line).Should().BeFalse($"another site can cause this event in a visitor's browser: {line}");
    }

    [Fact]
    public void FailRegex_WhenPathContainsForgedClient_ExtractsTheRealClient()
    {
        var forged = "/a client=192.0.2.1 ";
        var line = SecurityEventFormatter.Format(new SecurityEvent(SecurityEventKind.RateLimitExceeded, IPAddress.Parse("203.0.113.7"), forged), Timestamp, MaximumPathLength);

        var match = LoadFailRegex().Match(line);

        match.Groups["host"].Value.Should().Be("203.0.113.7");
    }

    [Fact]
    public void FailRegex_WhenClientIsUnknown_DoesNotMatch()
    {
        var line = SecurityEventFormatter.Format(new SecurityEvent(SecurityEventKind.RateLimitExceeded, ClientAddress: null, "/"), Timestamp, MaximumPathLength);

        LoadFailRegex().IsMatch(line).Should().BeFalse("a line without client address cannot lead to a ban");
    }

    private static Regex LoadFailRegex()
    {
        var filterPath = Path.Combine(SolutionDirectory.Path, "deploy", "fail2ban", "filter.d", "tidhold.conf");
        var failRegexLine = File.ReadAllLines(filterPath)
            .Single(line => line.StartsWith("failregex", StringComparison.Ordinal));
        var pattern = failRegexLine[(failRegexLine.IndexOf('=', StringComparison.Ordinal) + 1)..].Trim();

        // fail2ban replaces <HOST> with its own address pattern. An address-shaped group stands in for it here.
        return new Regex(
            pattern.Replace("<HOST>", @"(?<host>[0-9A-Fa-f.:]+)", StringComparison.Ordinal),
            RegexOptions.ExplicitCapture,
            TimeSpan.FromSeconds(2));
    }
}
