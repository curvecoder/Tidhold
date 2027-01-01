using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Tidhold.Sync.Desktop.Design;
using Tidhold.Sync.Desktop.Features.Folders;
using Tidhold.Sync.Desktop.Features.Review;
using Tidhold.Sync.Desktop.Features.Settings;
using Tidhold.Sync.Desktop.Icons;
using Tidhold.Sync.Desktop.Shell;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Desktop.Tests;

public sealed class PageTests
{
    [Fact]
    public Task Shell_WhenFilesWait_CountsThemAndOpensTheirPage() => InEnglishAsync(() =>
    {
        var shell = SampleData.Shell;

        SampleData.Overview.Attention.Should().BeEmpty("the shell gives the number");
        shell.Pages[2].Count.Should().Be(2);
        shell.Select(0);
        var overview = shell.Page.Should().BeOfType<Features.Overview.OverviewViewModel>().Subject;
        overview.State.Should().Be("The rest is up to date");
        overview.Attention.Should().Be("2 things to check");

        overview.ReviewCommand.Execute(null);

        shell.Page.Should().BeOfType<ReviewViewModel>();
    });

    [Theory]
    [InlineData(nameof(SyncState.UpToDate), false, "Everything is up to date", nameof(IconKind.Check))]
    [InlineData(nameof(SyncState.Offline), true, "The server does not answer", nameof(IconKind.RefreshCw))]
    [InlineData(nameof(SyncState.SignInRefused), true, "App password refused", nameof(IconKind.Close))]
    [InlineData(nameof(SyncState.FolderGone), true, "Folder missing from Tidhold", nameof(IconKind.Close))]
    [InlineData(nameof(SyncState.FolderUnavailable), true, "Folder not found", nameof(IconKind.Close))]
    public Task Overview_WhenTheRoundEnds_SaysHow(string state, bool isTrouble, string text, string icon) => InEnglishAsync(() =>
    {
        var overview = OverviewOf(new SampleHost { Status = new SyncStatus(Enum.Parse<SyncState>(state), []) });

        overview.Should().BeEquivalentTo(new { State = text, IsTrouble = isTrouble, StateIcon = Enum.Parse<IconKind>(icon) });
        overview.SynchroniseCommand.CanExecute(null).Should().BeTrue();
    });

    [Fact]
    public Task Overview_WhenAFileGoes_AddsItsRowWithoutMakingTheOthersAgain() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Status = new SyncStatus(SyncState.Working, []) };
        var overview = OverviewOf(host);
        var before = overview.Changes.ToList();

        host.Changes = [new SyncChange(SyncAction.Upload, "New.txt", string.Empty, SampleHost.Now), .. host.Changes.SkipLast(1)];
        overview.ShowProgress();

        overview.Changes.Should().HaveCount(before.Count);
        overview.Changes[0].Name.Should().Be("New.txt");
        overview.Changes.Skip(1).Zip(before).Should().OnlyContain(pair => ReferenceEquals(pair.First, pair.Second), "each row made again costs the window its time");
    });

    [Fact]
    public Task Overview_WhenTheRecentChangesAreHidden_ReadsThemNoMoreAndRemembersIt() => InEnglishAsync(() =>
    {
        var host = new SampleHost();
        var overview = OverviewOf(host);
        overview.RecentAction.Should().Be("Hide");

        overview.ToggleRecentCommand.Execute(null);
        host.Changes = [new SyncChange(SyncAction.Upload, "New.txt", string.Empty, SampleHost.Now)];
        overview.ShowProgress();

        overview.Changes.Should().BeEmpty();
        overview.HasRecent.Should().BeTrue("the button that brings the list back stays");
        overview.RecentAction.Should().Be("Show");
        host.Settings.ShowRecentChanges.Should().BeFalse();
        OverviewOf(host).Changes.Should().BeEmpty("the choice is kept for the next start");

        overview.ToggleRecentCommand.Execute(null);

        overview.Changes.Should().ContainSingle().Which.Name.Should().Be("New.txt");
    });

    [Fact]
    public Task Overview_WhenSeveralFoldersMove_ShowsTheFileOfEachBelowTheTotal() => InEnglishAsync(() =>
    {
        var links = SampleHost.SeveralMoving;
        var overview = OverviewOf(new SampleHost { HasMainFolder = false, Added = links });

        (overview.Progress?.Files).Should().Be("1,312 of 4,209 files", "the total counts them all");
        var lines = overview.Progress?.Lines ?? [];
        lines.Select(line => (line.Folder, line.Files, line.FileName, line.IsLargeFile)).Should().Equal(
            ("Vidéos", "2 of 9 files", "Film de la plage.mp4", true), ("Photos", "1,310 of 4,200 files", "Anniversaire.jpg", false));

        links[1].Progress = links[1].Progress is { } last ? last with { FilesDone = 1311, Path = "2026/Gâteau.jpg" } : null;
        overview.ShowProgress();

        (overview.Progress?.Lines).Should().Equal(lines, "a line made again at each file would blink");
        lines[1].FileName.Should().Be("Gâteau.jpg");

        links[0].Progress = null;
        overview.ShowProgress();

        (overview.Progress?.Lines.Select(line => line.Folder)).Should().Equal("Photos");
    });

    [Fact]
    public Task Overview_WhenARoundGoesFromFileToFile_KeepsItsHeight() => InEnglishAsync(() =>
    {
        var link = SampleHost.SeveralMoving[0];
        var shell = new Shell.ShellViewModel(new SampleHost { HasMainFolder = false, Added = [link] }, new SampleHost(), new SampleHost(), TimeProvider.System);
        var window = new MainWindow { DataContext = shell };
        window.Show();
        var large = link.Progress ?? throw new InvalidOperationException("The sample moves files.");

        var heights = new List<double>();
        foreach (var progress in new[] { large, large with { Path = string.Empty, FileDone = 0, FileSize = 0 }, large with { Path = "Note.txt", FileDone = 0, FileSize = 12 } })
        {
            link.Progress = progress;
            shell.ShowProgress();
            window.UpdateLayout();
            heights.Add(window.GetVisualDescendants().OfType<Border>().First(border => border.IsEffectivelyVisible && border.Classes.Contains("card")).Bounds.Height);
        }

        heights.Distinct().Should().ContainSingle("the list below would go up and down at each file");
        heights[0].Should().BePositive();
        window.Close();
    });

    [Fact]
    public Task Overview_WhenOnlyOneFolderIsLinked_DoesNotRepeatItsName() => InEnglishAsync(() =>
    {
        var progress = SampleHost.SeveralMoving[0].Progress;
        var overview = OverviewOf(new SampleHost { Status = new SyncStatus(SyncState.Working, []), Progress = progress });

        (overview.Progress?.Lines).Should().ContainSingle().Which.HasFolder.Should().BeFalse();
    });

    [Fact]
    public Task Folders_WhenAFolderMovesFiles_SaysHowFarItIsWithoutMakingTheRowsAgain() => InEnglishAsync(() =>
    {
        var links = SampleHost.SeveralMoving;
        var folders = new Features.Folders.FoldersViewModel(new SampleHost { HasMainFolder = false, Added = links }, new SampleHost());
        var rows = folders.Rows;

        rows.Select(row => (row.Activity.State, row.Activity.Detail)).Should().Equal(
            ("Synchronising", "2 of 9 files"), ("Synchronising", "1,310 of 4,200 files"), ("Comparing files…", string.Empty));

        links[0].Progress = links[0].Progress is { } last ? last with { FilesDone = 3 } : null;
        folders.ShowProgress();
        links[1].Progress = null;
        links[1].Status = new SyncStatus(SyncState.UpToDate, []);
        folders.Show();

        folders.Rows.Should().BeSameAs(rows, "a menu would close under the pointer");
        rows[0].Activity.Detail.Should().Be("3 of 9 files");
        (rows[1].Activity.State, rows[1].Activity.IsMoving).Should().Be(("Everything is up to date", false));
    });

    [Fact]
    public Task Overview_WhenTheServerAsksToWait_SaysSoUntilItGoesOn() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Status = new SyncStatus(SyncState.Working, []), WaitsUntil = SampleHost.Now.AddMinutes(1) };
        var overview = OverviewOf(host);

        overview.State.Should().Be("The server limits the requests");
        overview.Detail.Should().StartWith("The synchronisation goes on by itself around ");
        overview.IsTrouble.Should().BeFalse("it goes on without the user");

        host.WaitsUntil = null;
        overview.ShowProgress();

        overview.State.Should().Be("Comparing files…");
        overview.Detail.Should().BeEmpty();
    });

    [Fact]
    public Task Overview_WhenPaused_OffersOnlyToResume() => InEnglishAsync(() =>
    {
        var overview = OverviewOf(new SampleHost { Status = null, IsPaused = true });

        overview.State.Should().Be("Paused");
        overview.SynchroniseCommand.CanExecute(null).Should().BeFalse();
    });

    [Fact]
    public Task Review_WhenDeletionsWait_AsksForThem() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Status = new SyncStatus(SyncState.NeedsAgreement, [], 612) };
        var review = new ReviewViewModel(host, host);

        review.Deletions.Should().ContainSingle().Which.Text.Should().Be("612 deletions wait for your answer");
        review.Count.Should().Be(1);
        review.AgreeToDeletionsCommand.Execute(review.Deletions[0]);
        review.Count.Should().Be(0, "nothing waits for the user any more");
        review.Deletions.Should().ContainSingle().Which.Should().BeEquivalentTo(new { IsWaiting = false, Text = "612 deletions" });
    });

    [Fact]
    public Task Review_WhenAFolderIsGoneFromTidhold_OffersToKeepItOrToPutItBack() => InEnglishAsync(() =>
    {
        var pending = new PendingDeletions(612, 612, ["Album", "Notes", "a", "b", "c", "d", "e"], CanLeaveOut: true);
        var host = new SampleHost { Status = new SyncStatus(SyncState.NeedsAgreement, [], 612) { Pending = pending } };
        var review = new ReviewViewModel(host, host);

        var row = review.Deletions.Should().ContainSingle().Subject;
        row.Should().BeEquivalentTo(new
        {
            Places = "Gone from Tidhold, still on this computer (612): Album, Notes, a, b, c and 2 others",
            PutBack = "Put back in Tidhold",
            LeaveOut = "Keep here without synchronising",
            CanLeaveOut = true,
        });
        review.LeaveOutCommand.Execute(row);
        host.Answered.Should().Be(new DeletionAnswer(DeletionChoice.LeaveOut, 612, pending));
        review.Deletions.Should().ContainSingle().Which.IsWaiting.Should().BeFalse();
        review.PutBackCommand.Execute(row);
        host.Answered.Should().Be(new DeletionAnswer(DeletionChoice.PutBack, 612, pending));
    });

    [Theory]
    [InlineData("Photos", true)]
    [InlineData("Work", false)]
    public void Review_WhenAConflictIsInAProtectedFolder_SaysToUnlockItFirst(string folder, bool isLocked)
    {
        var host = new SampleHost
        {
            Status = new SyncStatus(SyncState.UpToDate, []) { Conflicts = [$"{folder}/a (conflict PC 2026-12-26 11-05-12).jpg"], Locked = new LockedFolders(["Photos"]) },
        };

        var page = new ReviewViewModel(host, host);

        page.Conflicts.Should().ContainSingle().Which.IsLocked.Should().Be(isLocked);
    }

    [Fact]
    public Task Review_WhenManyProtectedFilesWereChanged_OffersToPutThemBackAndNotToDeleteThem() => InEnglishAsync(() =>
    {
        var pending = new PendingDeletions(60, 0, ["Photos/2025"], CanLeaveOut: true) { Kind = PendingKind.Protected };
        var host = new SampleHost { Status = new SyncStatus(SyncState.NeedsAgreement, [], 60) { Pending = pending } };
        var review = new ReviewViewModel(host, host);

        review.Deletions.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Text = "60 files of protected folders were changed or deleted on this computer",
            Places = "Changed or gone from this computer: Photos/2025",
            PutBack = "Put Tidhold's versions back",
            LeaveOut = "Stop synchronising them",
            CanDelete = false,
        });
        review.PutBackCommand.Execute(review.Deletions[0]);
        host.Answered.Should().Be(new DeletionAnswer(DeletionChoice.PutBack, 60, pending));
    });

    [Fact]
    public Task Review_WhileAnAnswerIsAtWork_SaysHowFarItIs() => InEnglishAsync(() =>
    {
        var answer = new DeletionAnswer(DeletionChoice.DeleteToo, 612);
        var asked = new SyncStatus(SyncState.NeedsAgreement, [], 612);
        var host = new SampleHost { Status = new SyncStatus(SyncState.Working, []), Settled = asked, Answered = answer };
        var review = new ReviewViewModel(host, host);
        var row = review.Deletions.Should().ContainSingle().Subject;
        var work = row.Work ?? throw new InvalidOperationException("The answer is at work.");
        var texts = new List<string> { work.Text };

        host.Status = new SyncStatus(SyncState.Working, []) { Answered = answer };
        Look();
        (host.Deletions, host.Progress) = (new DeletionProgress(0, 612), SampleHost.SeveralMoving[0].Progress);
        Look();
        (host.Deletions, host.Progress) = (new DeletionProgress(153, 612), null);
        Look();
        host.Deletions = null;
        Look();

        texts.Should().Equal(
            "Answer saved. It is applied after the comparison under way.",
            "Applying your answer…",
            "The other files go first, then the deletions.",
            "153 of 612 handled",
            "153 of 612 handled");
        work.Should().BeEquivalentTo(new { IsCounted = true, Percent = 25d });
        review.Deletions.Should().ContainSingle().Which.Should().BeSameAs(row, "a bar made again at each look would start again");
        (host.Status, host.Settled, host.Answered) = (new SyncStatus(SyncState.UpToDate, []), null, null);
        review.Show();
        review.IsEmpty.Should().BeTrue();

        void Look()
        {
            review.ShowProgress();
            texts.Add(work.Text);
        }
    });

    [Fact]
    public Task Review_WhenOtherFilesWentAfterTheAnswer_SaysWhyItAsksAgain() => InEnglishAsync(() =>
    {
        var status = new SyncStatus(SyncState.NeedsAgreement, [], 620);
        var first = new SampleHost { Status = status };
        var again = new SampleHost { Status = status with { Answered = new DeletionAnswer(DeletionChoice.DeleteToo, 612) } };

        new ReviewViewModel(first, first).Deletions[0].Detail.Should().Be("Nothing is deleted until you choose.");
        new ReviewViewModel(again, again).Deletions[0].Should().BeEquivalentTo(new { IsWaiting = true, Detail = "Other files are gone since your answer. Look at the list again before you choose." });
    });

    [Fact]
    public Task Review_WhenARoundFollowsTheSecondQuestion_StillSaysWhyItAsksAgain() => InEnglishAsync(() =>
    {
        var status = new SyncStatus(SyncState.NeedsAgreement, [], 620);
        var host = new SampleHost { Status = status with { Answered = new DeletionAnswer(DeletionChoice.DeleteToo, 612) } };
        var review = new ReviewViewModel(host, host);
        var row = review.Deletions[0];

        host.Status = status;
        review.Show();
        var same = review.Deletions[0];
        host.Status = status with { Deletions = 5 };
        review.Show();

        same.Should().BeSameAs(row);
        review.Deletions[0].Detail.Should().Be("Nothing is deleted until you choose.", "it is another question");
    });

    // Each round reads the same deletions again. Made again under the pointer, a button would lose the click.
    [Fact]
    public Task Review_WhenTheNextRoundFindsTheSame_KeepsTheRow() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Status = Asked() };
        var review = new ReviewViewModel(host, host);
        var row = review.Deletions[0];

        host.Status = Asked();
        review.Show();

        review.Deletions.Should().ContainSingle().Which.Should().BeSameAs(row);

        static SyncStatus Asked() => new(SyncState.NeedsAgreement, [], 12) { Pending = new PendingDeletions(12, 12, ["Album"], CanLeaveOut: true) };
    });

    [Theory]
    [InlineData(0, "Gone from this computer, still in Tidhold (12): Album", "Put back on this computer", "Keep in Tidhold only")]
    [InlineData(12, "Gone from Tidhold, still on this computer (12): Album", "Put back in Tidhold", "Keep here without synchronising")]
    public Task Review_WhenTheComputerLostFiles_SaysWhichSide(int lostInTidhold, string places, string putBack, string leaveOut) => InEnglishAsync(() =>
    {
        var host = new SampleHost { Status = new SyncStatus(SyncState.NeedsAgreement, [], 12) { Pending = new PendingDeletions(12, lostInTidhold, ["Album"], CanLeaveOut: false) } };

        new ReviewViewModel(host, host).Deletions[0].Should().BeEquivalentTo(new { Places = places, PutBack = putBack, LeaveOut = leaveOut, CanLeaveOut = false });
    });

    // "Gone from one side only" did not say which, and the user had to guess before choosing for 1,800 files.
    [Fact]
    public Task Review_WhenBothSidesLostFiles_TellsWhatEachLost() => InEnglishAsync(() =>
    {
        string[] inTidhold = ["Archive", "Music", "Notes", "Old", "Papers", "Recipes"];
        var pending = new PendingDeletions(1842, 1500, [.. inTidhold, "Album"], CanLeaveOut: true) { PlacesInTidhold = inTidhold };
        var host = new SampleHost { Status = new SyncStatus(SyncState.NeedsAgreement, [], 1842) { Pending = pending } };

        var row = new ReviewViewModel(host, host).Deletions[0];

        row.Places.Split(Environment.NewLine).Should().Equal(
            "Gone from Tidhold, still on this computer (1,500): Archive, Music, Notes, Old, Papers and one more",
            "Gone from this computer, still in Tidhold (342): Album");
        row.PutBack.Should().Be("Put back on both sides");
    });

    [Fact]
    public Task FolderEditor_WhenAShareIsChosen_ShowsItsFoldersAndFollowsAllOfIt() => InEnglishAsync(() =>
    {
        var host = new SampleHost();
        var editor = new FolderEditorViewModel(host, host, link: null, "D:/Recipes", [], () => { });
        _ = editor.ReadAsync();

        editor.Sources.Select(source => source.Label).Should().Equal("My files", "Recettes (Paul Martin), read only", "Courses.txt (Paul Martin)");
        editor.ChosenSource = editor.Sources[1];
        editor.RemoteFolders.Select(node => node.Name).Should().Equal("Desserts", "Tarte aux pommes.docx");
        editor.IsReadOnly.Should().BeTrue();
        editor.RemoteFolder.Should().BeEmpty();
        editor.SaveCommand.Execute(null);

        host.Linked.Should().BeEquivalentTo(new FolderPair("D:/Recipes", string.Empty, []) { Share = host.Shares[0] });
    });

    [Fact]
    public Task FolderEditor_WhenASharedFileIsChosen_FollowsThatFileAlone() => InEnglishAsync(() =>
    {
        var host = new SampleHost();
        var editor = new FolderEditorViewModel(host, host, link: null, "D:/Lists", [], () => { });
        _ = editor.ReadAsync();

        editor.ChosenSource = editor.Sources[2];
        editor.IsFolderShown.Should().BeFalse();
        editor.SaveCommand.Execute(null);

        host.Linked.Should().BeEquivalentTo(new FolderPair("D:/Lists", string.Empty, ["Courses.txt"]) { Share = host.Shares[1] });
    });

    [Fact]
    public Task FolderEditor_WhenFilesAreOnlyOnTheComputer_LetsThemBeLeftOutBeforeTheyAreSent() => InEnglishAsync(() =>
    {
        var host = new SampleHost { OnComputer = [new KnownEntry("Keys", IsFolder: true), new KnownEntry("Keys/base.kdbx", IsFolder: false), new KnownEntry("a.txt", IsFolder: false)] };
        var editor = new FolderEditorViewModel(host, host, link: null, "D:/Home", [], () => { });
        _ = editor.ReadAsync();

        editor.Content.Select(node => node.Name).Should().Equal("Keys", "a.txt");
        editor.Content[0].IsExpanded = true;
        editor.Content[0].Children.Should().ContainSingle().Which.IsSynchronised = false;
        editor.RemoteFolder = "Papers";
        editor.SaveCommand.Execute(null);

        host.Linked.Should().BeEquivalentTo(new FolderPair("D:/Home", "Papers", []) { Excluded = ["Keys/base.kdbx"] });
    });

    [Fact]
    public Task FolderEditor_WhenAFileIsClearedWhileTheListIsReadAgain_KeepsTheChoice() => InEnglishAsync(() =>
    {
        var host = new SampleHost { OnComputer = [new KnownEntry("base.kdbx", IsFolder: false), new KnownEntry("a.txt", IsFolder: false)] };
        var editor = new FolderEditorViewModel(host, host, link: null, "D:/Home", [], () => { });
        _ = editor.ReadAsync();
        host.Disk = new TaskCompletionSource().Task;

        editor.RemoteFolder = "Papers";
        editor.Content.Single(node => string.Equals(node.Name, "base.kdbx", StringComparison.Ordinal)).IsSynchronised = false;
        editor.SaveCommand.Execute(null);

        host.Linked.Should().BeEquivalentTo(new { Excluded = new[] { "base.kdbx" } });
    });

    [Fact]
    public Task FolderEditor_WhenAnotherFolderIsChosen_ShowsNothingOfTheLastOne() => InEnglishAsync(() =>
    {
        var host = new SampleHost { OnComputer = [new KnownEntry("base.kdbx", IsFolder: false)] };
        var editor = new FolderEditorViewModel(host, host, link: null, "D:/Home", [], () => { });
        _ = editor.ReadAsync();
        host.Disk = new TaskCompletionSource().Task;

        editor.Folder = "D:/Other";

        editor.Content.Should().BeEmpty("a choice made there would be about another folder");
    });

    [Fact]
    public Task FolderEditor_WhenMoreWasLeftOutMeanwhile_DoesNotTakeItBack() => InEnglishAsync(() =>
    {
        var host = new SampleHost();
        var link = new SampleLink("main", (host.Profile ?? throw new InvalidOperationException("The sample is linked.")) with { ExcludedFolders = ["Archives"] }, null);
        var editor = new FolderEditorViewModel(host, host, link, link.Profile.Folder, [], () => { });
        _ = editor.ReadAsync();
        link.Profile = link.Profile with { ExcludedFolders = ["Archives", "Work"] };

        editor.SaveCommand.Execute(null);
        host.LeftOut.Should().BeNull("the user changed nothing");
        editor.Content.Single(node => string.Equals(node.Name, "Photos", StringComparison.Ordinal)).IsSynchronised = false;
        editor.SaveCommand.Execute(null);

        host.LeftOut.Should().Contain("Photos").And.NotContain("Archives", "only what the user changed is saved");
    });

    [Fact]
    public Task Folders_WhenThereAreSeveral_LetAnyOfThemBeRemoved() => InEnglishAsync(() =>
    {
        var alone = new SampleHost();
        var several = new SampleHost { Added = SampleHost.SeveralFolders };

        new FoldersViewModel(alone, alone).Rows.Should().ContainSingle().Which.CanRemove.Should().BeFalse("the settings end the synchronisation");
        new FoldersViewModel(several, several).Rows.Should().HaveCount(3).And.OnlyContain(row => row.CanRemove);
    });

    [Fact]
    public Task FolderEditor_WhenNoFolderFollowsEverything_MayDoSo() => InEnglishAsync(() =>
    {
        var host = new SampleHost { HasMainFolder = false, Added = SampleHost.SeveralFolders };
        var editor = new FolderEditorViewModel(host, host, link: null, SampleHost.OtherDisk("Home"), [], () => { });
        _ = editor.ReadAsync();

        editor.RemoteFolder = string.Empty;

        editor.SaveCommand.CanExecute(null).Should().BeTrue();
        editor.RemoteDetail.Should().Contain("leave it empty");
        editor.Content.Select(node => (node.Name, node.CanChoose)).Should().Contain([("Papiers", true), ("Photos", false)], "another link has the photos");
        editor.SaveCommand.Execute(null);
        host.Linked.Should().BeEquivalentTo(new { RemoteFolder = string.Empty, Files = Array.Empty<string>() });
    });

    [Fact]
    public Task FolderEditor_WhenALinkIsInsideTheFolder_LeavesItToThatLink() => InEnglishAsync(() =>
    {
        var home = SampleHost.Home("Documents");
        var host = new SampleHost { Added = [new SampleLink("keys", ProfileOf(Path.Combine(home, "Keys")) with { RemoteFolder = "Keys" }, null)], OnComputer = [new KnownEntry("Keys", IsFolder: true), new KnownEntry("a.txt", IsFolder: false)] };
        var editor = new FolderEditorViewModel(host, host, link: null, home, [], () => { });
        _ = editor.ReadAsync();

        editor.Content.Select(node => (node.Name, node.CanChoose, node.IsSynchronised)).Should().Equal(("Keys", false, false), ("a.txt", true, true));

        static SyncProfile ProfileOf(string folder) => new(new Uri("https://cloud.example.org/"), "camille", folder, "PC") { Main = SyncProfile.DefaultName };
    });

    [Fact]
    public Task FolderEditor_WhenItIsTheMainFolder_MayFollowOneFolderOrEverything() => InEnglishAsync(() =>
    {
        var host = new SampleHost();
        var editor = new FolderEditorViewModel(host, host, host.Links[0], host.Links[0].Profile.Folder, [], () => { });
        _ = editor.ReadAsync();

        editor.SaveCommand.CanExecute(null).Should().BeTrue("empty means everything");
        editor.RemoteDetail.Should().StartWith("Choose one, or leave it empty");
        editor.ChosenRemote = editor.RemoteFolders.Single(node => string.Equals(node.Name, "Photos", StringComparison.Ordinal));
        editor.Content.Select(node => node.Name).Should().Equal("2025", "2026", "Archives");
        editor.SaveCommand.Execute(null);

        host.Linked.Should().BeEquivalentTo(new { RemoteFolder = "Photos", Files = Array.Empty<string>() });
    });

    [Theory]
    [InlineData("2000", "80", 2000, 80, "Saved")]
    [InlineData(" 1 ", "100", 1, 100, "Saved")]
    [InlineData("0", "50", 500, 50, "Type a number of files from 1, and a share from 1 to 100.")]
    [InlineData("many", "50", 500, 50, "Type a number of files from 1, and a share from 1 to 100.")]
    [InlineData("500", "101", 500, 50, "Type a number of files from 1, and a share from 1 to 100.")]
    public Task Settings_WhenTheDeletionLimitIsTyped_KeepItOnlyWhenItMakesSense(string maximum, string percent, int kept, int keptPercent, string notice) => InEnglishAsync(() =>
    {
        var host = new SampleHost();
        var settings = new SettingsViewModel(host, host, host);
        (settings.MaximumDeletions, settings.MaximumDeletedPercent).Should().Be(("500", "50"));

        (settings.MaximumDeletions, settings.MaximumDeletedPercent) = (maximum, percent);
        settings.LimitDeletionsCommand.Execute(null);

        (host.Settings.MaximumDeletions, host.Settings.MaximumDeletedPercent, settings.Notice).Should().Be((kept, keptPercent, notice));
    });

    [Fact]
    public Task Settings_WhenTheGraphicsCardIsChosen_KeepItForTheNextStart() => InEnglishAsync(() =>
    {
        var host = new SampleHost();
        var settings = new SettingsViewModel(host, host, host);
        settings.UsesGraphicsCard.Should().BeFalse();

        settings.UsesGraphicsCard = true;
        Dispatcher.UIThread.RunJobs();

        (host.Settings.UseGraphicsCard, settings.UsesGraphicsCard, settings.Notice).Should().Be((true, true, "Saved. It applies the next time Tidhold Sync starts."));
    });

    [Fact]
    public Task Settings_WhenTheGraphicsCardCannotBeKept_ClearTheBoxAgain() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Keeping = Task.FromException(new UnauthorizedAccessException("refused")) };
        var box = GraphicsCardBoxOf(new SettingsViewModel(host, host, host));

        box.IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        box.IsChecked.Should().BeFalse("the box shows what was kept");
    });

    [Fact]
    public Task Settings_WhileTheGraphicsCardIsBeingKept_TakeNoOtherClick() => InEnglishAsync(() =>
    {
        var kept = new TaskCompletionSource();
        var host = new SampleHost { Keeping = kept.Task };
        var box = GraphicsCardBoxOf(new SettingsViewModel(host, host, host));

        box.IsChecked = true;
        box.IsEnabled.Should().BeFalse("a second click would be lost");
        kept.SetResult();
        Dispatcher.UIThread.RunJobs();

        (box.IsEnabled, box.IsChecked, host.Settings.UseGraphicsCard).Should().Be((true, true, true));
    });

    [Fact]
    public Task Settings_WhenTheGraphicsCardWasChosenElsewhere_ShowIt() => InEnglishAsync(() =>
    {
        var host = new SampleHost();
        var settings = new SettingsViewModel(host, host, host);
        _ = host.UseGraphicsCardAsync(isUsed: true);

        settings.Show();

        settings.UsesGraphicsCard.Should().BeTrue();
    });

    private static CheckBox GraphicsCardBoxOf(SettingsViewModel settings)
    {
        var window = new Window { Content = new SettingsView { DataContext = settings } };
        window.Show();
        return window.GetVisualDescendants().OfType<CheckBox>().Single(box => string.Equals(AutomationProperties.GetName(box), "Draw the window with the graphics card", StringComparison.Ordinal));
    }

    [Fact]
    public Task Settings_WhenNoPasswordWasTyped_ChangeNothing() => InEnglishAsync(() =>
        new SettingsViewModel(new SampleHost(), new SampleHost(), new SampleHost()).ChangePasswordCommand.CanExecute(null).Should().BeFalse());

    [Fact]
    public Task Folders_WhenSeveralAreLinked_TellWhatEachGoesWith() => InEnglishAsync(() =>
    {
        var folders = SampleData.Folders;

        folders.Rows.Select(row => (row.Name, row.Remote, row.CanRemove)).Should().Equal(
            ("Tidhold", "With all your Tidhold files", true), ("Photos", "With Photos in Tidhold", true), ("Mots de passe.kdbx", "At the top of Tidhold", true));
        folders.AskToRemoveCommand.Execute(folders.Rows[1]);
        folders.Question.Should().Be("Stop synchronising Photos?");
        folders.RemoveCommand.Execute(null);
        folders.Should().BeEquivalentTo(new { IsConfirming = false, Notice = "Photos is no longer synchronised. The files stay where they are." });
    });

    [Fact]
    public Task Folders_WhenTheMenuOfARowIsUsed_ActsOnThatRow() => InEnglishAsync(() =>
    {
        var shell = SampleData.SeveralShell;
        shell.Select(1);
        var window = new MainWindow { DataContext = shell };
        window.Show();
        var menu = window.GetVisualDescendants().OfType<Button>().Where(button => button.Flyout is not null).ElementAt(1);

        menu.Flyout?.ShowAt(menu);
        var remove = ((MenuFlyout?)menu.Flyout)?.Items.OfType<MenuItem>().Single(item => string.Equals(item.Header as string, "Remove", StringComparison.Ordinal));
        remove?.Command?.Execute(remove.CommandParameter);

        (((Features.Folders.FoldersViewModel)shell.Pages[1].Page).Removing?.Name).Should().Be("Photos");
        ((Features.Folders.FoldersViewModel)shell.Pages[1].Page).IsConfirming.Should().BeTrue();
        window.Close();
    });

    [Fact]
    public Task FolderEditor_WhenAFolderIsLeftOut_KeepsWhatIsBelowOutToo() => InEnglishAsync(() =>
    {
        var editor = SampleData.FolderEditor;
        editor.HasContent.Should().BeTrue();
        editor.Content.Select(node => (node.Name, node.IsSynchronised)).Should().Equal(("2025", true), ("2026", true), ("Brouillons", false), ("Couverture.jpg", true));
        var year = editor.Content[1];
        year.IsExpanded = true;
        year.Children.Select(node => node.Name).Should().Equal("Vacances", "Anniversaire.jpg");

        year.Children[1].IsSynchronised = false;
        year.Children[1].IsSynchronised.Should().BeFalse();
        year.Children[0].IsSynchronised.Should().BeTrue();
        year.IsSynchronised = false;

        year.Children.Should().OnlyContain(node => !node.CanChoose && !node.IsSynchronised);
        year.IsSynchronised = true;
        year.Children.Should().OnlyContain(node => node.IsSynchronised, "the choice made above replaced those below");
        editor.RemoteFolder = "Album";
        editor.Content.Select(node => (node.Name, node.IsSynchronised)).Should().Equal([("Brouillons", false)], "what is left out stays so, whatever the folder goes with");
    });

    [Fact]
    public Task FolderEditor_WhenAFilterIsAdded_ClearsWhatItMatchesAndSavesIt() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Added = SampleHost.SeveralFolders };
        var editor = new FolderEditorViewModel(host, host, host.Links[1], host.Links[1].Profile.Folder, [], () => { });
        _ = editor.ReadAsync();
        editor.Filters.Rows.Select(row => (row.Kind, row.Pattern)).Should().Equal(("Files", "*.tmp"), ("Folders", "Exports"));

        editor.Filters.Text = "20??";
        editor.Filters.AddCommand.Execute(null);
        var asFiles = editor.Content[0].IsSynchronised;
        (editor.Filters.Kind, editor.Filters.Text) = (1, "2025");
        editor.Filters.AddCommand.Execute(null);

        asFiles.Should().BeTrue("the filter is about files");
        editor.Content[0].Should().BeEquivalentTo(new { Name = "2025", IsSynchronised = false, CanChoose = false });
        editor.Content[1].IsSynchronised.Should().BeTrue();
        editor.Filters.RemoveCommand.Execute(editor.Filters.Rows[2]);
        editor.SaveCommand.Execute(null);
        host.Filters.Should().BeEquivalentTo(new FilterChange([new ExclusionFilter(true, "2025")], []));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Folders_WhenWhatIsLeftOutIsStillInTidhold_AskBeforeItGoesToTheTrash(bool goes) => InEnglishAsync(() =>
    {
        var trash = new TaskCompletionSource<int>();
        var found = new LeftOutEntries([], 612, 4);
        var host = new SampleHost { Added = SampleHost.SeveralFolders, StillThere = found, Trash = trash.Task };
        var page = new FoldersViewModel(host, host);
        page.ChangeCommand.Execute(page.Rows[1]);
        (page.Editor ?? throw new InvalidOperationException("The page was opened.")).Filters.Text = "*.bak";
        page.Editor.Filters.AddCommand.Execute(null);

        page.Editor.SaveCommand.Execute(null);

        var question = page.Leftover ?? throw new InvalidOperationException("Nothing was asked.");
        (page.IsList, question.Question, question.Warning).Should().Be((true, "612 excluded files are still in Tidhold", "Careful: 4 are not on this computer."));
        (goes ? (System.Windows.Input.ICommand)question.TrashCommand : question.KeepCommand).Execute(null);
        host.Trashed.Should().Be(goes ? found : null);
        question.Progress.Should().Be(goes ? "204 of 612 files handled" : string.Empty);
        trash.SetResult(12);
        page.HasLeftover.Should().BeFalse();
        page.Notice.Should().Be(goes ? "Of 612 files, 12 could not go to the trash of Tidhold." : string.Empty);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Leftover_WhenTheTrashIsCutShort_KeepsTheQuestion(bool isStopped) => InEnglishAsync(() =>
    {
        var trash = new TaskCompletionSource<int>();
        var closed = false;
        var question = new LeftoverViewModel(new SampleHost { Trash = trash.Task }, "photos", new LeftOutEntries([], 612, 0), _ => closed = true);
        question.TrashCommand.Execute(null);
        question.IsWorking.Should().BeTrue();

        if (isStopped)
        {
            question.StopCommand.Execute(null);
        }
        else
        {
            trash.SetException(new ServerUnavailableException(ServerProblem.Unreachable, "The request failed."));
        }

        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        (closed, question.IsWorking, question.HasProblem).Should().Be((false, false, !isStopped));
    });

    [Fact]
    public Task FolderEditor_WhenAFilterIsWrittenButNotAdded_ShowsItBeforeItIsSaved() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Added = SampleHost.SeveralFolders };
        var isClosed = false;
        var editor = new FolderEditorViewModel(host, host, host.Links[1], host.Links[1].Profile.Folder, [], () => isClosed = true);
        _ = editor.ReadAsync();

        editor.Filters.Text = "../x";
        editor.SaveCommand.Execute(null);
        var (notice, wasClosed) = (editor.Filters.Notice, isClosed);
        editor.Filters.Text = "node_modules";
        editor.SaveCommand.Execute(null);
        var (shown, stillOpen) = (editor.Filters.Notice, !isClosed);
        editor.SaveCommand.Execute(null);

        (shown, stillOpen).Should().Be(("The filter was added to the list. Check it, then save.", true));
        (notice, wasClosed).Should().Be(("\"../x\" cannot be a name. Examples: *.tmp or node_modules.", false));
        isClosed.Should().BeTrue();
        host.Filters.Should().BeEquivalentTo(new FilterChange([new ExclusionFilter(false, "node_modules")], []));
    });

    [Fact]
    public Task FolderEditor_WhenAFolderIsAdded_ProposesTheFiltersOfTheMainOne() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Added = SampleHost.SeveralFolders };
        var expected = host.Links[0].Profile.ReadFiltersForAll();

        var editor = new FolderEditorViewModel(host, host, link: null, "D:/Work", [], () => { });

        editor.Filters.Read().Should().Equal(expected);
        editor.Filters.Hint.Should().Be("*.tmp");
        editor.Filters.Kind = 1;
        editor.Filters.Hint.Should().Be("node_modules");
    });

    [Fact]
    public Task FolderEditor_WhenSomethingIsOnlyInTidhold_OffersItsContentOrTakesTheFileAlone() => InEnglishAsync(() =>
    {
        var host = new SampleHost();
        var editor = new Features.Folders.FolderEditorViewModel(host, host, link: null, "D:/Empty", [], () => { });
        _ = editor.ReadAsync();
        editor.RemoteFolders.Select(node => node.Name).Should().Contain("Budget familial.ods");

        editor.ChosenRemote = editor.RemoteFolders[2];
        editor.Should().BeEquivalentTo(new { RemoteFolder = "Photos", IsOfFiles = false, HasContent = true });
        editor.ChosenRemote = editor.RemoteFolders[3];

        editor.Should().BeEquivalentTo(new { RemoteFolder = string.Empty, Files = "Budget familial.ods", IsOfFiles = true, HasContent = false });
        editor.SaveCommand.CanExecute(null).Should().BeTrue();
    });

    [Fact]
    public Task Overview_WhenOneOfSeveralFoldersIsInTrouble_NamesIt() => InEnglishAsync(() =>
    {
        var gone = (SampleLink)SampleHost.SeveralFolders[0] with { Status = new SyncStatus(SyncState.FolderGone, []) };
        var overview = OverviewOf(new SampleHost { Added = [gone] });

        overview.Should().BeEquivalentTo(new { State = "Folder missing from Tidhold", IsTrouble = true, Folder = "2 synchronised folders" });
        overview.Detail.Should().StartWith(gone.Profile.Folder);
    });

    [Theory]
    [InlineData(true, "You have the latest version.")]
    [InlineData(false, "The search failed. Check your connection, then try again.")]
    public Task Settings_WhenAnUpdateIsLookedFor_SayWhatWasFound(bool isReachable, string text) => InEnglishAsync(() =>
    {
        var host = new SampleHost { IsReachable = isReachable };
        var settings = new SettingsViewModel(host, host, host);

        settings.CheckUpdateCommand.Execute(null);

        settings.UpdateState.Should().Be(text);
        settings.CanSearch.Should().BeTrue();
    });

    [Fact]
    public Task Shell_WhenAnUpdateIsReady_OffersToInstallIt() => InEnglishAsync(() =>
    {
        var shell = SampleData.UpdateShell;

        shell.Should().BeEquivalentTo(new { HasUpdate = true, UpdateLabel = "Install version 1.1.0" });
        SampleData.Shell.HasUpdate.Should().BeFalse();
        shell.InstallUpdateCommand.Execute(null);
        shell.Page.Should().BeOfType<SettingsViewModel>().Which.UpdateState.Should().StartWith("The installation failed", "the sample refuses it");
        shell.Show();
        ((SettingsViewModel)shell.Pages[3].Page).UpdateState.Should().StartWith("The installation failed", "a round that ends does not erase it");
        var host = new SampleHost { Profile = null, ReadyVersion = "1.1.0" };
        new ShellViewModel(host, host, host, TimeProvider.System).HasUpdateBeforeLink.Should().BeTrue("the sign-in has no side bar");
    });

    [Theory]
    [InlineData("", "Settings")]
    [InlineData("de-DE", "Settings")]
    [InlineData("fr-CA", "Réglages")]
    public Task ShowIn_WhenTheSystemHasAnotherLanguage_ShowsOneOfTheTexts(string culture, string text) => WithoutScreen.RunAsync(() =>
    {
        var application = (App)(Application.Current ?? throw new InvalidOperationException("The session starts the application."));
        application.Resources.Clear();

        application.ShowIn(CultureInfo.GetCultureInfo(culture));

        UserText.Of("settings.title").Should().Be(text);
    });

    [Fact]
    public Task Buttons_WhenReadAloud_SayWhatTheyDo() => InEnglishAsync(() =>
    {
        foreach (var page in new[] { 0, 1, 2, 3 })
        {
            var shell = SampleData.SeveralShell;
            shell.Select(page);
            var window = new MainWindow { DataContext = shell };
            window.Show();

            var names = window.GetVisualDescendants().OfType<Button>().Where(button => button.TemplatedParent is null)
                .Select(button => ControlAutomationPeer.CreatePeerForElement(button).GetName());

            names.Should().NotBeEmpty().And.NotContain(name => string.IsNullOrWhiteSpace(name) || name.Contains("Avalonia", StringComparison.Ordinal));
            window.Close();
        }
    });

    [Fact]
    public Task Lines_WhenReadAloud_SayWhatTheyShow() => InEnglishAsync(() =>
    {
        var shell = SampleData.SeveralShell;
        shell.Select(1);
        var folders = (Features.Folders.FoldersViewModel)shell.Pages[1].Page;
        folders.ChangeCommand.Execute(folders.Rows[1]);
        folders.Editor?.ChooseRemoteCommand.Execute(null);
        var window = new MainWindow { DataContext = shell };
        window.Show();

        var names = window.GetVisualDescendants().OfType<Control>().Where(line => line is ListBoxItem or TreeViewItem)
            .Select(line => ControlAutomationPeer.CreatePeerForElement(line).GetName()).ToList();

        names.Should().Contain(["Synchronisation", "Folders", "To check", "Settings", "Papiers"])
            .And.NotContain(name => string.IsNullOrWhiteSpace(name) || name.Contains("Tidhold.Sync", StringComparison.Ordinal));
        window.Close();
    });

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(5_000_000_000, "4.7 GB")]
    [InlineData(500_000_000, "477 MB")]
    public Task OfSize_WhenGivenBytes_WritesThemInTheRightUnit(long bytes, string expected) => InEnglishAsync(() => UserText.OfSize(bytes).Should().Be(expected));

    [Theory]
    [InlineData(20, "less than a minute left")]
    [InlineData(61, "about 2 min left")]
    [InlineData(3700, "about 1 h 02 left")]
    public Task OfRemaining_WhenGivenATime_RoundsItUp(int seconds, string expected) => InEnglishAsync(() => UserText.OfRemaining(TimeSpan.FromSeconds(seconds)).Should().Be(expected));

    private static Features.Overview.OverviewViewModel OverviewOf(SampleHost host)
    {
        var shell = new ShellViewModel(host, host, host, TimeProvider.System);
        return shell.Page.Should().BeOfType<Features.Overview.OverviewViewModel>().Subject;
    }

    private static Task InEnglishAsync(Action test) => WithoutScreen.RunAsync(() =>
    {
        ((App)(Application.Current ?? throw new InvalidOperationException("The session starts the application."))).ShowIn(CultureInfo.GetCultureInfo("en-US"));
        test();
    });
}
