using System.Globalization;
using Avalonia;
using AwesomeAssertions;
using Tidhold.Sync.Desktop.Design;
using Tidhold.Sync.Desktop.Features.Folders;
using Tidhold.Sync.Desktop.Features.Overview;
using Tidhold.Sync.Desktop.Features.Review;
using Tidhold.Sync.Desktop.Features.SignIn;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Tests;

/// <summary>A folder that already holds files when it is linked, as the pages show it (ADR 0079).</summary>
public sealed class FirstLinkPageTests
{
    [Fact]
    public Task Review_WhenFilesAreOnlyHere_TellsHowManyAndHowLarge() => InEnglishAsync(() =>
    {
        var pending = new PendingDeletions(1250, 0, ["old", "a.txt"], CanLeaveOut: true) { Kind = PendingKind.OnlyHere, Bytes = 3 * 1024 * 1024 };
        var host = new SampleHost { Status = new SyncStatus(SyncState.NeedsAgreement, [], 1250) { Pending = pending } };

        var row = new ReviewViewModel(host, host).Deletions.Should().ContainSingle().Subject;

        row.Text.Should().Be("1,250 files are only on this computer (3.0 MB)");
        row.Places.Should().Be("Not in Tidhold: old, a.txt");
        row.Detail.Should().Be("Nothing is copied until you choose. What you put in the trash stays there for a while.");
        (row.PutBack, row.LeaveOut, row.Agree).Should().Be(("Send to Tidhold", "Keep here without synchronising", "Put in the trash"));
        row.CanDelete.Should().BeTrue();
    });

    [Fact]
    public Task Editor_WhenTidholdIsRight_SaysSoWithTheNewFolder() => InEnglishAsync(() =>
    {
        var host = new SampleHost();
        var editor = new FolderEditorViewModel(host, host, link: null, "D:/Recipes", [], () => { }) { IsTidholdRight = true };

        editor.SaveCommand.Execute(null);

        (host.Linked?.First).Should().Be(FirstComparison.ServerIsRight);
    });

    [Fact]
    public Task SignIn_WhenTidholdIsRight_SaysSoWithTheLink() => InEnglishAsync(() =>
    {
        var host = new SampleHost();
        var page = new SignInViewModel(host, host) { Server = "cloud.example.org", UserName = "camille", Password = "a", Folder = "D:/Files", IsTidholdRight = true };

        page.ConnectCommand.Execute(null);

        host.First.Should().Be(FirstComparison.ServerIsRight);
    });

    [Fact]
    public Task Folders_WhenAnotherComputerNamedOne_OffersToTakeItBack() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Status = new SyncStatus(SyncState.FolderOfAnother, []) };
        var page = new FoldersViewModel(host, host);

        page.TakeBackCommand.Execute(null);

        page.HasTaken.Should().BeTrue();
        page.TakenText.Should().StartWith("Another computer put its mark on ").And.EndWith(host.Links[0].Profile.Folder);
        page.Rows[0].Activity.State.Should().Be("Folder of another computer");
        host.TakenBack.Should().Be(host.Links[0].Name);
    });

    [Fact]
    public Task Progress_WhenFilesAreCompared_TellsThemApartFromThoseToCopy() => InEnglishAsync(() =>
    {
        var progress = new SyncProgress(0, 0, 0, 0, string.Empty, IsUpload: false, 0, 0, 0, Remaining: null) { ComparedDone = 300, ComparedTotal = 1200 };
        var link = new SampleHost { Status = new SyncStatus(SyncState.Working, []), Progress = progress }.Links[0];
        var (page, row) = (new ProgressViewModel(), new FolderActivity());

        page.Show([(link, progress)], isNamed: false);
        row.Show(link);
        var compared = (page.Files, page.Volume, page.Percent, row.State);
        page.Show([(link, progress with { FilesDone = 2, FilesTotal = 5, BytesDone = 1024, BytesTotal = 2048 })], isNamed: false);

        compared.Should().Be(("300 of 1,200 files compared", string.Empty, 25, "Comparing files…"));
        (page.Files, page.Volume).Should().Be(("2 of 5 files", "1.0 KB of 2.0 KB, 900 files left to compare"));
    });

    // The copies end first. Still told as « 16 of 16 files » while thousands of deletions ran, the application looked stuck.
    [Fact]
    public Task Progress_WhenOnlyDeletionsAreLeft_TellsHowFarTheyAre() => InEnglishAsync(() =>
    {
        var copying = new SyncProgress(15, 16, 512, 1024, "docs/a.txt", IsUpload: true, 0, 512, 0, Remaining: null) { DeletedTotal = 14032 };
        var deleting = copying with { FilesDone = 16, BytesDone = 1024, Path = string.Empty, FileSize = 0, DeletedDone = 3508 };
        var link = new SampleHost { Status = new SyncStatus(SyncState.Working, []), Progress = deleting }.Links[0];
        var (page, row) = (new ProgressViewModel(), new FolderActivity());

        page.Show([(link, copying)], isNamed: false);
        var before = (page.Files, page.Percent, page.Lines[0].HasFile);
        page.Show([(link, deleting)], isNamed: false);
        row.Show(link);

        before.Should().Be(("15 of 16 files", 50, true));
        (page.Files, page.Volume, page.Percent, page.Lines[0].HasFile).Should().Be(("3,508 of 14,032 deletions", string.Empty, 25, false));
        (row.State, row.Detail, row.Percent).Should().Be(("Synchronising", "3,508 of 14,032 deletions", 25));
    });

    private static Task InEnglishAsync(Action action) => WithoutScreen.RunAsync(() =>
    {
        ((App)(Application.Current ?? throw new InvalidOperationException("The session starts the application."))).ShowIn(CultureInfo.GetCultureInfo("en"));
        action();
    });
}
