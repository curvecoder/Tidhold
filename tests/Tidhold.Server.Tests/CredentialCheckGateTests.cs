using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Accounts;
using Tidhold.Server.Passwords;

namespace Tidhold.Server.Tests;

/// <summary>The locks per address and per account taken by a password check, within the allowance of its hash (ADR 0043).</summary>
public sealed class CredentialCheckGateTests
{
    private const string Account = "alice";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EnterAsync_WhenTheAccountStaysHeldBeyondTheWait_ThrowsBusyAndFreesTheAddress()
    {
        var gate = new CredentialCheckGate();
        using var other = await gate.EnterAsync("other-client", Account, Token);
        var wait = new PasswordCheckWait(TimeProvider.System, TimeSpan.FromMilliseconds(100));

        var queued = () => gate.EnterAsync("this-client", Account, wait, Token);

        (await queued.Should().ThrowAsync<PasswordHashingBusyException>()).Which.RetryAfter.Should().Be(TimeSpan.FromSeconds(1));
        using var next = await gate.EnterAsync("this-client", "bob", new PasswordCheckWait(TimeProvider.System, TimeSpan.Zero), Token);
    }

    [Fact]
    public async Task EnterAsync_WhenTheWaitIsSpentAndTheLocksAreFree_EntersAtOnce()
    {
        var clock = new FakeTimeProvider();
        var wait = new PasswordCheckWait(clock, TimeSpan.FromSeconds(5));
        clock.Advance(TimeSpan.FromSeconds(6));

        using var slot = await new CredentialCheckGate().EnterAsync("this-client", Account, wait, Token);

        wait.Remaining.Should().Be(TimeSpan.Zero);
    }
}
