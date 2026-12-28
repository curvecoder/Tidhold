using System.Globalization;
using Avalonia;
using AwesomeAssertions;
using Tidhold.Sync.Desktop.Design;
using Tidhold.Sync.Desktop.Features.Review;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Rounds;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Desktop.Tests;

/// <summary>What the user does with the files left alone (ADR 0070).</summary>
public sealed class ProblemPageTests
{
    [Fact]
    public Task Review_WhenFilesAreLeftAlone_ShowsThemByFolder() => InEnglishAsync(() =>
    {
        var review = ReviewOf(new SampleHost { Status = LeftAlone("web/build/bin/a", "web/build/bin/b", "docs/c.txt", "docs/old/d.txt", "e.txt") });

        review.Count.Should().Be(5);
        review.Problems.Select(node => (node.Name, node.Reason)).Should().Equal(
            ("docs", "2 files"), ("web/build/bin", "2 files"), ("e.txt", "It is a link to another place. Tidhold Sync does not follow links."));
        review.Problems[0].Children.Select(node => node.Name).Should().Equal("old", "c.txt");
        review.Problems.Should().OnlyContain(node => !node.IsExpanded);
        review.ExcludeCommand.CanExecute(null).Should().BeFalse("nothing is ticked");
    });

    [Fact]
    public Task Review_WhenAFolderIsTickedAndExcluded_MakesOneFilterOnceConfirmed() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Status = LeftAlone("web/build/bin/a", "web/build/bin/b", "e*.txt"), StillThere = new LeftOutEntries([], 12, 1) };
        var review = ReviewOf(host);
        review.Problems[0].IsTicked = true;
        review.Problems[1].IsTicked = true;

        review.ExcludeCommand.Execute(null);

        review.Problems[0].Children.Should().OnlyContain(node => node.IsTicked == true);
        host.Filters.Should().BeNull("the user has not confirmed");
        review.ExclusionQuestion.Should().Be("Exclude these 2 items from the synchronisation?");
        review.Exclusions.Select(line => line.Pattern).Should().Equal("web/build/bin", "/e?.txt");
        review.Show();
        review.IsConfirming.Should().BeTrue("the news of a round do not take the question away");
        review.ConfirmExclusionCommand.Execute(null);
        host.Filters.Should().BeEquivalentTo(new FilterChange([new ExclusionFilter(IsFolder: true, "web/build/bin"), new ExclusionFilter(IsFolder: false, "/e?.txt"), new ExclusionFilter(IsFolder: true, "/e?.txt")], []),
            "nothing tells whether the last one is a file or a folder");
        review.IsConfirming.Should().BeFalse();
        review.HasLeftover.Should().BeTrue("Tidhold still holds 12 files of them");
    });

    // An exclusion may wait for a round to end. A second one asked meanwhile could not be confirmed.
    [Fact]
    public Task Review_WhileAnExclusionIsApplied_SaysSoAndAllowsNoOther() => InEnglishAsync(() =>
    {
        var applied = new TaskCompletionSource();
        var host = new SampleHost { Status = LeftAlone("a.txt", "b.txt"), Excluding = applied.Task };
        var review = ReviewOf(host);
        review.Problems[0].IsTicked = true;
        review.ExcludeCommand.Execute(null);

        review.ConfirmExclusionCommand.Execute(null);
        var during = (review.IsExcluding, review.ExcludeCommand.CanExecute(null));
        applied.SetResult();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        during.Should().Be((true, false));
        (review.IsExcluding, review.ExcludeCommand.CanExecute(null)).Should().Be((false, true));
    });

    // A folder moved to another disk, with a link in its place. Kept out as a file only, it would be deleted from Tidhold once
    // the link goes.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Review_WhenTidholdKnowsWhatIsExcluded_MakesTheFilterOfItsKind(bool isFolder) => InEnglishAsync(() =>
    {
        var host = new SampleHost { Status = LeftAlone("Photos/2026"), InTidhold = [new KnownEntry("Photos", IsFolder: true), new KnownEntry("Photos/2026", isFolder)] };
        var review = ReviewOf(host);
        review.Problems[0].Children[0].IsTicked = true;

        review.ExcludeCommand.Execute(null);
        review.ConfirmExclusionCommand.Execute(null);

        host.Filters.Should().BeEquivalentTo(new FilterChange([new ExclusionFilter(isFolder, "Photos/2026")], []));
    });

    [Theory]
    [InlineData("Readme.txt", "README.txt")]
    [InlineData("a*.txt", "a1.txt")]
    [InlineData("docs/a.txt", "Docs")]
    public Task Review_WhenTheFilterWouldTakeANeighbour_RefusesToExclude(string path, string other) => InEnglishAsync(() =>
    {
        var review = ReviewOf(new SampleHost { Status = LeftAlone(path), InTidhold = [new KnownEntry(other, IsFolder: !other.Contains('.', StringComparison.Ordinal))] });
        review.Problems[0].IsTicked = true;

        review.ExcludeCommand.Execute(null);

        review.IsConfirming.Should().BeFalse();
        review.Notice.Should().Be($"{review.Problems[0].Path} cannot be excluded, because that would also leave out {other}. You can ignore it.");
    });

    [Fact]
    public Task Review_WhenTheLinkGoesWithAnotherFolder_ForgetsWhatWasToConfirm() => InEnglishAsync(() =>
    {
        var profile = new SampleHost().Links[0].Profile;
        var links = new List<ISyncLink> { new SampleLink("docs", profile, LeftAlone("a.txt")) };
        var review = ReviewOf(new SampleHost { HasMainFolder = false, Added = links });
        review.Problems[0].IsTicked = true;
        review.ExcludeCommand.Execute(null);
        review.IsConfirming.Should().BeTrue();

        links[0] = new SampleLink("docs", profile with { Folder = SampleHost.OtherDisk("Other") }, LeftAlone("a.txt"));
        review.Show();

        review.IsConfirming.Should().BeFalse();
    });

    [Fact]
    public Task Review_WhenOnlyFilesOfAFolderAreTicked_NeverExcludesTheFolder() => InEnglishAsync(() =>
    {
        var review = ReviewOf(new SampleHost { Status = LeftAlone("docs/a.txt", "docs/b.txt") });
        var folder = review.Problems[0];
        folder.Children[0].IsTicked = true;
        folder.IsTicked.Should().BeNull();
        folder.Children[1].IsTicked = true;

        review.ExcludeCommand.Execute(null);

        folder.IsTicked.Should().BeNull("it also holds files that go well");
        review.Exclusions.Select(line => line.Pattern).Should().Equal("docs/a.txt", "docs/b.txt");
        folder.Children[1].IsTicked = false;
        review.IsConfirming.Should().BeFalse("the question was about another choice");
    });

    [Fact]
    public Task Review_WhenFilesAreIgnored_CountsThemNoMoreUntilAskedAgain() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Status = LeftAlone("docs/a.txt", "docs/b.txt", "c.txt") };
        var review = ReviewOf(host);
        review.Problems[0].IsTicked = true;

        review.IgnoreCommand.Execute(null);

        review.Count.Should().Be(1);
        review.Ignored.Should().Be("2 files that are not synchronised are ignored.");
        host.Ignored.Should().Equal(new IgnoredProblem("docs/a.txt", "Link"), new IgnoredProblem("docs/b.txt", "Link"));
        review.IgnoreAllCommand.Execute(null);
        (review.Count, review.HasProblems, review.IsEmpty).Should().Be((0, false, false));
        review.StopIgnoringCommand.Execute(null);
        (review.Count, review.HasIgnored).Should().Be((3, false));
    });

    [Fact]
    public Task Review_WhenAnIgnoredFileIsLeftAloneForAnotherReason_TellsOfItAgain() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Status = LeftAlone("a.txt") };
        _ = host.IgnoreAsync(SyncProfile.DefaultName, [new IgnoredProblem("a.txt", nameof(SyncProblemKind.TooLarge))]);

        ReviewOf(host).Count.Should().Be(1);
    });

    [Fact]
    public Task Review_WhenARoundEnds_KeepsWhatTheUserOpenedAndTicked() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Status = LeftAlone("docs/a.txt", "docs/b.txt") };
        var review = ReviewOf(host);
        review.Problems[0].IsExpanded = true;
        review.Problems[0].Children[1].IsTicked = true;

        host.Status = LeftAlone("docs/a.txt", "docs/b.txt", "docs/c.txt");
        review.Show();

        review.Problems[0].IsExpanded.Should().BeTrue();
        review.Problems[0].Children.Select(node => node.IsTicked).Should().Equal(false, true, false);
    });

    [Fact]
    public Task Review_WhenAFileIsOpened_ShowsItsFolder() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Status = LeftAlone("docs/old/a.txt", "b.txt") };
        var review = ReviewOf(host);
        var top = host.Links[0].Profile.Folder;

        review.OpenCommand.Execute(review.Problems[0].Children[0]);
        host.Opened.Should().Be(Path.Combine(top, "docs", "old"));

        review.OpenCommand.Execute(review.Problems[1]);
        host.Opened.Should().Be(top);
    });

    [Fact]
    public Task Review_WhenALinkFollowsAFewFiles_DoesNotOfferToExcludeThem() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Status = new SyncStatus(SyncState.UpToDate, []) };
        var profile = host.Links[0].Profile with { Files = ["keys.kdbx"] };
        var review = ReviewOf(new SampleHost { Status = host.Status, Added = [new SampleLink("keys", profile, LeftAlone("keys.kdbx"))] });

        var linked = review.Problems.Should().ContainSingle().Subject;
        (linked.CanTick, linked.IsExpanded, linked.Name).Should().Be((false, true, profile.Folder));
        linked.Children[0].IsTicked = true;
        review.ExcludeCommand.CanExecute(null).Should().BeFalse();
        review.IgnoreCommand.CanExecute(null).Should().BeTrue();
    });

    [Theory]
    [InlineData(0, "Some files are not synchronised. You can exclude or ignore them.")]
    [InlineData(1, "Nothing changes until you decide.")]
    public Task Overview_WhenThingsAreToCheck_SpeaksOfAChoiceOnlyWhenThereIsOne(int conflicts, string expected) => InEnglishAsync(() =>
    {
        var status = LeftAlone("a.txt") with { Conflicts = [.. Enumerable.Repeat("b (conflict PC 2026-12-26 11-05-12).txt", conflicts)] };
        var host = new SampleHost { Status = status };
        var shell = new Shell.ShellViewModel(host, host, host, TimeProvider.System);
        shell.Select(0);

        shell.Page.Should().BeOfType<Features.Overview.OverviewViewModel>().Which.AttentionDetail.Should().Be(expected);
    });

    private static ReviewViewModel ReviewOf(SampleHost host) => new(host, host);

    private static SyncStatus LeftAlone(params string[] paths) =>
        new(SyncState.HasProblems, [.. paths.Select(path => new SyncProblem(path, string.Empty, SyncProblemKind.Link))]);

    private static Task InEnglishAsync(Action action) => WithoutScreen.RunAsync(() =>
    {
        ((App)(Application.Current ?? throw new InvalidOperationException("The session starts the application."))).ShowIn(CultureInfo.GetCultureInfo("en"));
        action();
    });
}
