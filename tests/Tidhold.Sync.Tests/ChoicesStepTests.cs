using AwesomeAssertions;
using Tidhold.Sync.Local;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Tests;

/// <summary>What a link does with the exclusions of the other computers (ADR 0080).</summary>
public sealed class ChoicesStepTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Own = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Other = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static readonly SyncProfile Link = new(new Uri("https://localhost/"), "ana", "D:/Files", "PC") { ChoicesId = Own, ExcludedFolders = ["old"] };

    [Fact]
    public void Of_WhenAnotherComputerLeavesOutMore_OffersOnlyWhatIsMissing()
    {
        var step = ChoicesStep.Of(Link, [Choices(Own, 0, "old"), Choices(Other, 1, "OLD", "old/deep", "cache")]);

        step.Follow.Should().BeNull("the user decides");
        step.Offers.Should().ContainSingle().Which.Excluded.Should().Equal("cache");
    }

    [Fact]
    public void Of_WhenTheUserSawItOrHasItAll_OffersNothing()
    {
        ChoicesStep.Of(Link with { ChoicesSeenAt = Noon.AddHours(1) }, [Choices(Other, 1, "cache")]).Offers.Should().BeEmpty();
        ChoicesStep.Of(Link, [Choices(Other, 1, "old")]).Offers.Should().BeEmpty();
    }

    [Fact]
    public void Of_WhenBothKeepTheSame_FollowsTheLastChange()
    {
        var step = ChoicesStep.Of(Common(Link), [Choices(Own, 0, "old") with { IsCommon = true }, Choices(Other, 1, "cache") with { IsCommon = true }]);

        (step.Follow?.Excluded ?? []).Should().Equal("cache");
        step.Offers.Should().BeEmpty("nothing is asked");
    }

    // Its own change is not told yet: following would undo what the user just did here.
    [Fact]
    public void Of_WhenTheChoicesChangedHere_DoesNotFollow() =>
        ChoicesStep.Of(Common(Link) with { ExcludedFolders = ["mine"] }, [Choices(Own, 0, "old") with { IsCommon = true }, Choices(Other, 1, "cache") with { IsCommon = true }]).Follow.Should().BeNull();

    // It took the first change of the other computer, and the connection was lost before it could tell. The second change must
    // not be taken for older than what this one tells.
    [Fact]
    public void Of_WhenTheLastFollowWasNotToldYet_StillFollowsTheNextChange()
    {
        var followed = Link with { HasSameChoices = true, ExcludedFolders = ["old", "cache"] };
        followed = followed with { Shared = SharedChoices.Of(followed, Noon.AddHours(1)) };

        var step = ChoicesStep.Of(followed, [Choices(Own, 0, "old") with { IsCommon = true }, Choices(Other, 2, "old", "cache", "more") with { IsCommon = true }]);

        (step.Follow?.Excluded ?? []).Should().Equal("old", "cache", "more");
    }

    // The other computer has not taken the last change made here.
    [Fact]
    public void Of_WhenTheOtherComputerIsLate_DoesNotGoBackToItsList() =>
        ChoicesStep.Of(Common(Link) with { Shared = SharedChoices.Of(Common(Link), Noon.AddHours(3)) }, [Choices(Own, 3, "old") with { IsCommon = true }, Choices(Other, 1, "cache") with { IsCommon = true }]).Follow.Should().BeNull();

    // A laptop with a small disk imposes nothing.
    [Fact]
    public void Of_WhenTheOtherComputerKeepsItsOwn_DoesNotFollowIt()
    {
        var step = ChoicesStep.Of(Common(Link), [Choices(Own, 0, "old") with { IsCommon = true }, Choices(Other, 1, "cache")]);

        step.Follow.Should().BeNull();
        step.Offers.Should().BeEmpty();
    }

    // The box was just ticked here: the common list is there already. What this computer leaves out joins it, or its files
    // would come back without a question.
    [Fact]
    public void Of_WhenTheBoxWasJustTicked_JoinsTheOthersEvenIfTheirChangeIsOlder()
    {
        var step = ChoicesStep.Of(Link with { HasSameChoices = true }, [Choices(Own, 2, "old"), Choices(Other, 1, "cache") with { IsCommon = true }]);

        (step.Follow?.Excluded ?? []).Should().Equal("old", "cache");
    }

    [Fact]
    public void Of_WhenTheOthersLeaveNothingOut_KeepsItsOwnListWhenItJoins() =>
        ChoicesStep.Of(Link with { HasSameChoices = true }, [Choices(Own, 0, "old"), Choices(Other, 1) with { IsCommon = true }]).Follow.Should().BeNull();

    [Fact]
    public void Of_WhenTheLinkIsOfFiles_DoesNothing() =>
        ChoicesStep.Of(Link with { Files = ["a.txt"], ExcludedFolders = [] }, [Choices(Other, 1, "cache")]).Offers.Should().BeEmpty();

    [Fact]
    public void IsSameAs_WhenTheOrderAndTheCaseDiffer_IsTrue() =>
        (Choices(Other, 1, "B", "a") with { Filters = [new ExclusionFilter(IsFolder: false, "*.tmp")] })
            .IsSameAs(Link with { ExcludedFolders = ["A", "b"], Filters = [new ExclusionFilter(IsFolder: false, "*.TMP")] }).Should().BeTrue();

    private static SyncProfile Common(SyncProfile link)
    {
        var common = link with { HasSameChoices = true };
        return common with { Shared = SharedChoices.Of(common, Noon) };
    }

    private static ComputerChoices Choices(Guid id, int hours, params string[] excluded) => new(id, "OTHER", IsCommon: false, Noon.AddHours(hours), excluded, []);
}
