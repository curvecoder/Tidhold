using System.Globalization;
using Avalonia;
using AwesomeAssertions;
using Tidhold.Sync.Desktop.Design;
using Tidhold.Sync.Desktop.Features.Settings;
using Tidhold.Sync.Desktop.Features.SignIn;
using Tidhold.Sync.Desktop.Shell;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Tests;

/// <summary>Finding a computer again after it was installed anew (ADR 0082).</summary>
public sealed class RestorePageTests
{
    private static readonly string Here = Path.GetFullPath("/here");

    [Fact]
    public Task Search_WhenTheAccountIsNotGiven_CannotStart() => InEnglishAsync(() =>
    {
        var page = new SignInViewModel(new SampleHost(), new SampleHost());

        var before = page.Restore.SearchCommand.CanExecute(null);
        (page.Server, page.UserName, page.Password) = ("cloud.example.org", "camille", "a");

        (before, page.Restore.SearchCommand.CanExecute(null)).Should().Be((false, true));
    });

    [Fact]
    public Task Search_WhenTidholdKeepsNone_SaysWhy() => InEnglishAsync(() =>
    {
        var none = Opened(new SampleHost { Computers = [] });
        var unknown = Opened(new SampleHost { Computers = null });

        (none.IsOpen, none.Problem).Should().Be((false, "No computer is backed up for this account."));
        unknown.Problem.Should().StartWith("This server does not back up computers");
    });

    [Fact]
    public Task Restore_WhenOneFolderIsUntickedAndOneMoved_LinksWhatTheUserChose() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Computers = [ComputerOf(new SavedFolder(Here, string.Empty) { Excluded = ["Archives"] }, new SavedFolder(Here, "Photos"))] };
        var page = Opened(host);

        page.Folders[1].IsTaken = false;
        page.Folders[0].Folder = Path.Combine(Here, "moved");
        page.TakesSettings = false;
        page.RestoreCommand.Execute(null);

        var folder = (host.Restored?.Folders).Should().ContainSingle().Subject;
        folder.Folder.Should().Be(Path.Combine(Here, "moved"));
        folder.Excluded.Should().Equal("Archives");
        (host.Restored?.LeftAside).Should().ContainSingle("the main folder must not bring it back").Which.RemoteFolder.Should().Be("Photos");
        (host.Restored?.Settings).Should().BeNull();
        page.IsOpen.Should().BeFalse();
    });

    [Fact]
    public Task Restore_WhenTheFolderIsOneOfAnotherSystem_WaitsForAnotherPlace() => InEnglishAsync(() =>
    {
        var elsewhere = OperatingSystem.IsWindows() ? "/home/camille/Files" : "D:/Files";
        var page = Opened(new SampleHost { Computers = [ComputerOf(new SavedFolder(elsewhere, string.Empty))] });

        var before = page.RestoreCommand.CanExecute(null);
        var was = page.Folders[0].Was;
        page.Folders[0].Folder = Here;

        (before, page.RestoreCommand.CanExecute(null)).Should().Be((false, true));
        was.Should().Be($"Location on DESKTOP: {elsewhere}");
    });

    // The window leaves this page as soon as there is a link: the user would never read what is missing.
    [Fact]
    public Task Restore_WhenOneFolderCannotBeLinked_StaysUntilTheUserReadWhy() => InEnglishAsync(() =>
    {
        var host = new SampleHost
        {
            Computers = [ComputerOf(new SavedFolder(Here, string.Empty), new SavedFolder(Here, "Photos"))],
            NotRestored = [new NotRestored("E:/Photos", new LinkProblem(LinkProblemKind.FolderMissing), null)],
        };
        var shell = new ShellViewModel(host, host, host, TimeProvider.System);
        var page = new SignInViewModel(host, host) { Server = "cloud.example.org", UserName = "camille", Password = "a" };
        page.Restore.SearchCommand.Execute(null);

        page.Restore.RestoreCommand.Execute(null);
        var told = page.Restore.Left;
        var isTelling = page.Restore.IsTelling;
        page.Restore.ContinueCommand.Execute(null);

        shell.IsLinked.Should().BeTrue();
        told.Should().ContainSingle().Which.Should().StartWith("E:/Photos: ");
        (isTelling, page.Restore.IsTelling).Should().Be((true, false));
    });

    [Fact]
    public Task Restore_WhenNoFolderCanBeLinked_LeavesTheUserInTheList() => InEnglishAsync(() =>
    {
        var page = Opened(new SampleHost
        {
            Profile = null,
            Computers = [ComputerOf(new SavedFolder(Here, string.Empty))],
            NotRestored = [new NotRestored(Here, null, new IOException("The disk is full."))],
        });

        page.RestoreCommand.Execute(null);

        (page.IsOpen, page.IsTelling).Should().Be((true, false));
        page.Left.Should().Equal($"{Here}: The disk is full.");
    });

    // Some folders are linked already: the list would be a dead end, since the account is taken.
    [Fact]
    public Task Restore_WhenItFailsAfterAFolderWasLinked_LetsTheUserGoOn() => InEnglishAsync(() =>
    {
        var failing = new SampleHost { RestoreFailure = new IOException("The disk is full.") };
        var unlinked = new SampleHost { Profile = null, RestoreFailure = new IOException("The disk is full.") };
        var (page, other) = (Opened(failing), Opened(unlinked));

        page.RestoreCommand.Execute(null);
        other.RestoreCommand.Execute(null);

        (page.Problem, page.IsTelling).Should().Be(("The disk is full.", true));
        (other.Problem, other.IsTelling).Should().Be(("The disk is full.", false));
    });

    [Fact]
    public Task Settings_WhenTheBackupCouldNotBeDeleted_SaySo() => InEnglishAsync(() =>
    {
        var host = new SampleHost { IsSaved = false, Settings = new SyncSettings { KeepComputerInTidhold = false } };

        new SettingsViewModel(host, host, host).Saved.Should().Be("The backup could not be deleted yet. The application tries again regularly.");
    });

    // Both at once, the list would open behind the window and be there at the next sign-in.
    [Fact]
    public Task Connect_WhenTheComputersAreBeingRead_Waits() => InEnglishAsync(() =>
    {
        var answer = new TaskCompletionSource();
        var host = new SampleHost { Reading = answer.Task };
        var page = new SignInViewModel(host, host) { Server = "cloud.example.org", UserName = "camille", Password = "a" };

        page.Restore.SearchCommand.Execute(null);
        var during = page.ConnectCommand.CanExecute(null);
        answer.SetResult();

        during.Should().BeFalse();
    });

    // The fields stay in sight while the server answers.
    [Fact]
    public Task Restore_WhenTheUserNameChangedDuringTheSearch_UsesTheAccountThatWasRead() => InEnglishAsync(() =>
    {
        var answer = new TaskCompletionSource();
        var host = new SampleHost { Reading = answer.Task, Computers = [ComputerOf(new SavedFolder(Here, string.Empty))] };
        var page = new SignInViewModel(host, host) { Server = "cloud.example.org", UserName = "camille", Password = "a" };

        page.Restore.SearchCommand.Execute(null);
        page.UserName = "paul";
        answer.SetResult();
        page.Restore.RestoreCommand.Execute(null);

        (host.Restored?.UserName).Should().Be("camille");
    });

    // Otherwise the list closes under a restoration, and with it the only button that leads further.
    [Fact]
    public Task Restore_WhenTheComputerIsBeingForgotten_Waits() => InEnglishAsync(() =>
    {
        var answer = new TaskCompletionSource();
        var page = Opened(new SampleHost { Forgetting = answer.Task, Computers = [ComputerOf(new SavedFolder(Here, string.Empty))] });

        page.ForgetCommand.Execute(null);
        var during = (page.RestoreCommand.CanExecute(null), page.CloseCommand.CanExecute(null));
        answer.SetResult();

        during.Should().Be((false, false));
        page.IsOpen.Should().BeFalse();
    });

    [Fact]
    public Task Restore_WhenTheSettingsCannotBeWritten_StaysUntilTheUserReadIt() => InEnglishAsync(() =>
    {
        var page = Opened(new SampleHost { Computers = [ComputerOf(new SavedFolder(Here, string.Empty))], NotRestored = [new NotRestored("settings.json", null, new IOException("The disk is full."))] });

        page.RestoreCommand.Execute(null);

        (page.IsTelling, page.Left.Count).Should().Be((true, 1), "the only folder is linked, and the settings are missing");
    });

    [Fact]
    public Task Search_WhenTheServerGivesLimitsThatCannotBe_ShowsTheOnesThatWillBeUsed() => InEnglishAsync(() =>
    {
        var page = Opened(new SampleHost { Computers = [ComputerOf(new SavedFolder(Here, string.Empty)) with { Settings = new SavedSettings(MaximumDeletions: -5, MaximumDeletedPercent: 200) }] });

        page.SettingsDetail.Should().Contain("500").And.Contain("50").And.NotContain("200");
    });

    [Fact]
    public Task Settings_WhenTheLimitsChangedElsewhere_ShowsThemAndKeepsWhatIsTyped() => InEnglishAsync(() =>
    {
        var host = new SampleHost();
        var page = new SettingsViewModel(host, host, host);

        host.Settings = new SyncSettings { MaximumDeletions = 10, MaximumDeletedPercent = 5 };
        page.Show();
        var taken = (page.MaximumDeletions, page.MaximumDeletedPercent);
        page.MaximumDeletions = "20";
        page.Show();

        taken.Should().Be(("10", "5"));
        page.MaximumDeletions.Should().Be("20");
    });

    [Fact]
    public Task Forget_WhenConfirmed_ForgetsThatComputerAlone() => InEnglishAsync(() =>
    {
        var host = new SampleHost();
        var page = Opened(host);

        page.AskToForgetCommand.Execute(null);
        var before = host.Forgotten;
        page.ForgetCommand.Execute(null);

        before.Should().BeNull();
        host.Forgotten.Should().Be(SampleHost.FormerComputer.Id);
        page.IsOpen.Should().BeFalse();
    });

    [Fact]
    public Task Settings_WhenTheBackupFailedOrSucceeded_SaySo() => InEnglishAsync(() =>
    {
        var failed = new SampleHost { IsSaved = false };
        var saved = new SampleHost();

        new SettingsViewModel(failed, failed, failed).Saved.Should().Be("The last backup failed. The application tries again regularly.");
        new SettingsViewModel(saved, saved, saved).Saved.Should().StartWith("Last backup: ");
    });

    private static SavedComputer ComputerOf(params SavedFolder[] folders) => new(Guid.NewGuid(), "DESKTOP", SampleHost.Now, folders, new SavedSettings());

    private static RestoreViewModel Opened(SampleHost host)
    {
        var page = new SignInViewModel(host, host) { Server = "cloud.example.org", UserName = "camille", Password = "a" };
        page.Restore.SearchCommand.Execute(null);
        return page.Restore;
    }

    private static Task InEnglishAsync(Action action) => WithoutScreen.RunAsync(() =>
    {
        ((App)(Application.Current ?? throw new InvalidOperationException("The session starts the application."))).ShowIn(CultureInfo.GetCultureInfo("en"));
        action();
    });
}
