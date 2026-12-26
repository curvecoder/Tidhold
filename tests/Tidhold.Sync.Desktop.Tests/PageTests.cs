using System.Globalization;
using Avalonia;
using AwesomeAssertions;
using Tidhold.Sync.Desktop.Design;
using Tidhold.Sync.Desktop.Features.Review;
using Tidhold.Sync.Desktop.Features.Settings;
using Tidhold.Sync.Desktop.Icons;
using Tidhold.Sync.Desktop.Shell;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Tests;

public sealed class PageTests
{
    [Fact]
    public Task Shell_WhenFilesWait_CountsThemAndOpensTheirPage() => InEnglishAsync(() =>
    {
        var shell = SampleData.Shell;

        SampleData.Overview.Attention.Should().BeEmpty("the shell gives the number");
        shell.Pages[1].Count.Should().Be(2);
        shell.Select(0);
        var overview = shell.Page.Should().BeOfType<Features.Overview.OverviewViewModel>().Subject;
        overview.State.Should().Be("The rest is up to date");
        overview.Attention.Should().Be("2 files need your attention");

        overview.ReviewCommand.Execute(null);

        shell.Page.Should().BeOfType<ReviewViewModel>();
    });

    [Theory]
    [InlineData(nameof(SyncState.UpToDate), false, "Everything is up to date", nameof(IconKind.Check))]
    [InlineData(nameof(SyncState.Offline), true, "The server does not answer", nameof(IconKind.RefreshCw))]
    [InlineData(nameof(SyncState.SignInRefused), true, "App password refused", nameof(IconKind.Close))]
    [InlineData(nameof(SyncState.FolderUnavailable), true, "Folder not found", nameof(IconKind.Close))]
    public Task Overview_WhenTheRoundEnds_SaysHow(string state, bool isTrouble, string text, string icon) => InEnglishAsync(() =>
    {
        var overview = OverviewOf(new SampleHost { Status = new SyncStatus(Enum.Parse<SyncState>(state), []) });

        overview.Should().BeEquivalentTo(new { State = text, IsTrouble = isTrouble, StateIcon = Enum.Parse<IconKind>(icon) });
        overview.SynchroniseCommand.CanExecute(null).Should().BeTrue();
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

        review.DeletionsText.Should().Be("612 deletions wait for your agreement");
        review.Count.Should().Be(1);
        review.AgreeToDeletionsCommand.Execute(null);
        review.IsEmpty.Should().BeTrue();
    });

    [Fact]
    public Task Settings_WhenOpened_ShowTheFoldersLeftOut() => InEnglishAsync(() =>
    {
        var settings = new SettingsViewModel(new SampleHost(), new SampleHost());

        settings.Folders.Select(folder => (folder.Name, folder.IsSynchronised)).Should().Equal(("Archives", false), ("Papiers", true), ("Vacances", true));
        settings.ChangePasswordCommand.CanExecute(null).Should().BeFalse("no password was typed");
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
        var shell = new ShellViewModel(host, host, TimeProvider.System);
        return shell.Page.Should().BeOfType<Features.Overview.OverviewViewModel>().Subject;
    }

    private static Task InEnglishAsync(Action test) => WithoutScreen.RunAsync(() =>
    {
        ((App)(Application.Current ?? throw new InvalidOperationException("The session starts the application."))).ShowIn(CultureInfo.GetCultureInfo("en-US"));
        test();
    });
}
