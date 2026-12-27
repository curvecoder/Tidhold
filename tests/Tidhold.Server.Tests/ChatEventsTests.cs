using AwesomeAssertions;
using Microsoft.Extensions.Options;
using Tidhold.Server.Chat;
using Xunit;

namespace Tidhold.Server.Tests;

/// <summary>The open event streams of the chat (ADR 0026).</summary>
public sealed class ChatEventsTests
{
    private readonly ChatEvents _events = new(Options.Create(new ChatOptions()));

    [Fact]
    public void Dispose_WhenItWasTheLastStreamOfTheAccount_ForgetsTheAccount()
    {
        var account = Guid.NewGuid();
        var first = _events.Subscribe(account);
        var second = _events.Subscribe(account);

        first?.Dispose();
        var afterFirst = _events.ListeningAccounts;
        second?.Dispose();

        afterFirst.Should().Be(1);
        _events.ListeningAccounts.Should().Be(0);
        _events.IsListening(account).Should().BeFalse();
    }

    [Fact]
    public void Subscribe_WhenTheAccountLeftBefore_ListensAgain()
    {
        var account = Guid.NewGuid();
        _events.Subscribe(account)?.Dispose();

        using var stream = _events.Subscribe(account);

        stream.Should().NotBeNull();
        _events.IsListening(account).Should().BeTrue();
    }
}
