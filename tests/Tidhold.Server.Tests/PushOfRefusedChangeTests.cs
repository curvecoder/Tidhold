using AwesomeAssertions;
using Tidhold.Server.Activity;
using Tidhold.Server.Push;

namespace Tidhold.Server.Tests;

/// <summary>A refused change of a protected folder is a warning, whatever the user wants to hear about shares (ADR 0076).</summary>
public sealed class PushOfRefusedChangeTests
{
    [Theory]
    [InlineData(true, PushKinds.None)]
    [InlineData(false, PushKinds.Shares)]
    internal void NoticeOf_WhenAChangeWasRefused_GoesWithNoChoiceAboutShares(bool wasRefused, PushKinds expected)
    {
        var entry = new ActivityEntry { RecipientId = Guid.NewGuid(), Kind = ActivityKind.FilesAdded, WasRefused = wasRefused, Actor = "Ben", Target = "Photos", Count = 1 };

        (PushActivityInterceptor.NoticeOf(entry)?.Kind).Should().Be(expected);
    }
}
