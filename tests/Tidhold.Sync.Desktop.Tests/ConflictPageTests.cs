using System.Globalization;
using Avalonia;
using AwesomeAssertions;
using Tidhold.Sync.Desktop.Design;
using Tidhold.Sync.Desktop.Features.Review;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Tests;

/// <summary>Many conflicts ended at once (ADR 0079).</summary>
public sealed class ConflictPageTests
{
    private const string First = "a (conflict PC 2026-12-31 08-00-00).txt";
    private const string Second = "b (conflict PC 2026-12-31 08-00-00).txt";

    [Theory]
    [InlineData(ConflictChoice.Original, "Keep the original of these 2 files?")]
    [InlineData(ConflictChoice.Copy, "Keep the copy of these 2 files?")]
    [InlineData(ConflictChoice.Both, "Keep both versions of these 2 files?")]
    internal Task Review_WhenManyConflictsAreEnded_AsksOnceAndEndsThemAll(ConflictChoice choice, string question) => InEnglishAsync(() =>
    {
        var host = HostOf(First, Second);
        var review = new ReviewViewModel(host, host);

        review.AskAboutConflictsCommand.Execute(choice);
        var (asked, before) = (review.ConflictQuestion, host.Ended);
        review.ConfirmConflictsCommand.Execute(null);

        asked.Should().Be(question);
        before.Should().BeNull("the user has not confirmed");
        host.Ended.Should().BeEquivalentTo((host.Links[0].Name, new[] { First, Second }, choice));
        (review.IsConfirmingConflicts, review.HasConflicts, review.Done).Should().Be((false, false, "2 conflicts are settled."));
    });

    [Fact]
    public Task Review_WhenAConflictComesAfterTheQuestion_LeavesItOut() => InEnglishAsync(() =>
    {
        var host = HostOf(First, Second);
        var review = new ReviewViewModel(host, host);
        review.AskAboutConflictsCommand.Execute(ConflictChoice.Original);

        host.Status = StatusOf(First, Second, "Later (conflict PC 2026-12-26 12-05-12).txt");
        review.Show();
        review.ConfirmConflictsCommand.Execute(null);

        (host.Ended?.Paths ?? []).Should().Equal(First, Second);
    });

    [Fact]
    public Task Review_WhenSomeConflictsCannotEnd_KeepsThemAndSaysHowMany() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Status = StatusOf(First, Second), Busy = [Second] };
        var review = new ReviewViewModel(host, host);

        review.AskAboutConflictsCommand.Execute(ConflictChoice.Original);
        review.ConfirmConflictsCommand.Execute(null);

        review.Conflicts.Select(row => row.Path).Should().Equal(Second);
        review.Notice.Should().Be("1 of 2 conflicts could not be settled. A file is open in another program, or was just changed.");
    });

    [Fact]
    public Task Review_WhenAConflictIsInAProtectedFolder_LeavesItOut() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Status = StatusOf(First, Second, "Photos/" + First) with { Locked = new LockedFolders(["Photos"]) } };
        var review = new ReviewViewModel(host, host);

        review.AskAboutConflictsCommand.Execute(ConflictChoice.Copy);
        review.ConfirmConflictsCommand.Execute(null);

        (host.Ended?.Paths ?? []).Should().Equal(First, Second);
    });

    [Fact]
    public Task Review_WhenBothVersionsWereKept_NoLongerShowsTheConflict() => InEnglishAsync(() =>
    {
        var host = HostOf(First, Second);
        _ = host.IgnoreAsync(SyncProfile.DefaultName, [IgnoredProblem.OfConflict(First)]);

        var review = new ReviewViewModel(host, host);

        review.Conflicts.Select(row => row.Path).Should().Equal(Second);
        review.HasIgnored.Should().BeTrue("the user may see it again");
        review.HasManyConflicts.Should().BeFalse();
    });

    private static SampleHost HostOf(params string[] conflicts) => new() { Status = StatusOf(conflicts) };

    private static SyncStatus StatusOf(params string[] conflicts) => new(SyncState.UpToDate, []) { Conflicts = conflicts };

    private static Task InEnglishAsync(Action action) => WithoutScreen.RunAsync(() =>
    {
        ((App)(Application.Current ?? throw new InvalidOperationException("The session starts the application."))).ShowIn(CultureInfo.GetCultureInfo("en"));
        action();
    });
}
