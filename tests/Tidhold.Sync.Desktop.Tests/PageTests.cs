using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.VisualTree;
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
        var settings = new SettingsViewModel(new SampleHost(), new SampleHost(), new SampleHost());

        settings.Folders.Select(folder => (folder.Name, folder.IsSynchronised)).Should().Equal(("Archives", false), ("Papiers", true), ("Vacances", true));
        settings.ChangePasswordCommand.CanExecute(null).Should().BeFalse("no password was typed");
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
        ((SettingsViewModel)shell.Pages[2].Page).UpdateState.Should().StartWith("The installation failed", "a round that ends does not erase it");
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
        foreach (var page in new[] { 0, 1, 2 })
        {
            var shell = SampleData.Shell;
            shell.Select(page);
            var window = new MainWindow { DataContext = shell };
            window.Show();

            var names = window.GetVisualDescendants().OfType<Button>().Where(button => button.TemplatedParent is null)
                .Select(button => ControlAutomationPeer.CreatePeerForElement(button).GetName());

            names.Should().NotBeEmpty().And.NotContain(name => string.IsNullOrWhiteSpace(name) || name.Contains("Avalonia", StringComparison.Ordinal));
            window.Close();
        }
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
