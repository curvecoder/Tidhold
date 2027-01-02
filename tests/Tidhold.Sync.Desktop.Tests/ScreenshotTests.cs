using System.Globalization;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Styling;
using AwesomeAssertions;
using Tidhold.Sync.Desktop.Design;
using Tidhold.Sync.Desktop.Features.Folders;
using Tidhold.Sync.Desktop.Shell;

namespace Tidhold.Sync.Desktop.Tests;

public sealed class ScreenshotTests
{
    private static readonly Dictionary<string, Func<ShellViewModel>> Screens = new(StringComparer.Ordinal)
    {
        ["main"] = () => SampleData.Shell,
        ["moving"] = () => SampleData.MovingShell,
        ["moving-folders"] = () => SampleData.SeveralMovingShell,
        ["folders-moving"] = () =>
        {
            var shell = SampleData.SeveralMovingShell;
            shell.Select(1);
            return shell;
        },
        ["short"] = () => SampleData.ShortShell,
        ["comparing"] = () => SampleData.ComparingShell,
        ["limited"] = () => SampleData.LimitedShell,
        ["offline"] = () => SampleData.OfflineShell,
        ["sign-in"] = () => SampleData.UnlinkedShell,
        ["waiting"] = () => new ShellViewModel(new SampleHost { IsWaitingForTrash = true }, new SampleHost(), new SampleHost(), TimeProvider.System),
        ["folders"] = () => PageOf(1),
        ["folder"] = () =>
        {
            var shell = PageOf(1);
            var folders = (FoldersViewModel)shell.Pages[1].Page;
            folders.ChangeCommand.Execute(folders.Rows[1]);
            return shell;
        },
        ["restore"] = () => SampleData.RestoreShell,
        ["compared"] = () =>
        {
            var shell = SampleData.ComparedShell;
            var folders = (FoldersViewModel)shell.Pages[1].Page;
            folders.ChangeCommand.Execute(folders.Rows[0]);
            return shell;
        },
        ["leftover"] = () => SampleData.LeftoverShell,
        ["review"] = () => PageOf(2),
        ["problems"] = () => ProblemsOf(isConfirming: false),
        ["excluding"] = () => ProblemsOf(isConfirming: true),
        ["deletions"] = () =>
        {
            var shell = SampleData.DeletionsShell;
            shell.Select(2);
            return shell;
        },
        ["protected"] = () =>
        {
            var shell = SampleData.ProtectedShell;
            shell.Select(2);
            return shell;
        },
        ["deleting"] = () =>
        {
            var shell = SampleData.DeletingShell;
            shell.Select(2);
            return shell;
        },
        ["new-folder"] = () =>
        {
            var shell = SampleData.NewFolderShell;
            var content = ((FoldersViewModel)shell.Pages[1].Page).Editor?.Content ?? [];
            content[1].IsExpanded = true;
            content[1].Children[0].IsSynchronised = false;
            return shell;
        },
        ["new-share"] = () => SampleData.NewShareShell,
        ["other-choices"] = () => SampleData.OtherChoicesShell,
        ["offer"] = () => SampleData.OfferShell,
        ["conflicts"] = () => SampleData.ConflictsShell,
        ["settings"] = () => PageOf(3),
        ["update"] = () => SampleData.UpdateShell,
    };

    private static ShellViewModel ProblemsOf(bool isConfirming)
    {
        var shell = SampleData.ProblemsShell;
        shell.Select(2);
        var review = (Features.Review.ReviewViewModel)shell.Pages[2].Page;
        review.Problems[1].IsExpanded = true;
        review.Problems[1].Children[1].IsTicked = true;
        if (isConfirming)
        {
            review.ExcludeCommand.Execute(null);
        }

        return shell;
    }

    [Theory]
    [InlineData("main", "fr", false)]
    [InlineData("main", "fr", true)]
    [InlineData("main", "en", false)]
    [InlineData("moving", "fr", false)]
    [InlineData("moving", "fr", true)]
    [InlineData("moving", "en", false)]
    [InlineData("moving-folders", "fr", false)]
    [InlineData("moving-folders", "fr", true)]
    [InlineData("moving-folders", "en", false)]
    [InlineData("folders-moving", "fr", false)]
    [InlineData("folders-moving", "fr", true)]
    [InlineData("folders-moving", "en", false)]
    [InlineData("short", "fr", false)]
    [InlineData("short", "fr", true)]
    [InlineData("comparing", "fr", false)]
    [InlineData("comparing", "fr", true)]
    [InlineData("comparing", "en", false)]
    [InlineData("limited", "fr", false)]
    [InlineData("offline", "fr", false)]
    [InlineData("offline", "fr", true)]
    [InlineData("offline", "en", false)]
    [InlineData("sign-in", "fr", false)]
    [InlineData("sign-in", "fr", true)]
    [InlineData("sign-in", "en", false)]
    [InlineData("protected", "fr", false)]
    [InlineData("protected", "fr", true)]
    [InlineData("protected", "en", false)]
    [InlineData("leftover", "fr", false)]
    [InlineData("leftover", "fr", true)]
    [InlineData("leftover", "en", false)]
    [InlineData("folders", "fr", false)]
    [InlineData("folders", "fr", true)]
    [InlineData("folders", "en", false)]
    [InlineData("folder", "fr", false)]
    [InlineData("folder", "fr", true)]
    [InlineData("folder", "en", false)]
    [InlineData("review", "fr", false)]
    [InlineData("review", "fr", true)]
    [InlineData("review", "en", false)]
    [InlineData("problems", "fr", false)]
    [InlineData("problems", "fr", true)]
    [InlineData("problems", "en", false)]
    [InlineData("excluding", "fr", false)]
    [InlineData("excluding", "en", false)]
    [InlineData("deletions", "fr", false)]
    [InlineData("deletions", "fr", true)]
    [InlineData("deletions", "en", false)]
    [InlineData("deleting", "fr", false)]
    [InlineData("deleting", "fr", true)]
    [InlineData("deleting", "en", false)]
    [InlineData("new-folder", "fr", false)]
    [InlineData("new-folder", "fr", true)]
    [InlineData("new-folder", "en", false)]
    [InlineData("new-share", "fr", false)]
    [InlineData("new-share", "fr", true)]
    [InlineData("new-share", "en", false)]
    [InlineData("restore", "fr", false)]
    [InlineData("restore", "fr", true)]
    [InlineData("restore", "en", false)]
    [InlineData("compared", "fr", false)]
    [InlineData("compared", "fr", true)]
    [InlineData("compared", "en", false)]
    [InlineData("other-choices", "fr", false)]
    [InlineData("other-choices", "fr", true)]
    [InlineData("other-choices", "en", false)]
    [InlineData("offer", "fr", false)]
    [InlineData("offer", "fr", true)]
    [InlineData("offer", "en", false)]
    [InlineData("conflicts", "fr", false)]
    [InlineData("conflicts", "fr", true)]
    [InlineData("conflicts", "en", false)]
    [InlineData("settings", "fr", false)]
    [InlineData("settings", "fr", true)]
    [InlineData("settings", "en", false)]
    [InlineData("update", "fr", false)]
    [InlineData("waiting", "fr", false)]
    [InlineData("waiting", "fr", true)]
    [InlineData("waiting", "en", false)]
    public Task MainWindow_WithSampleData_IsDrawn(string screen, string language, bool isDark) => WithoutScreen.RunAsync(() =>
    {
        var application = (App)(Application.Current ?? throw new InvalidOperationException("The session starts the application."));
        application.ShowIn(CultureInfo.GetCultureInfo(language));
        application.RequestedThemeVariant = isDark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow { DataContext = Screens[screen]() };
        window.Show();
        if (screen is "settings" or "restore" or "compared" or "other-choices" or "sign-in" or "folder" or "new-folder" or "new-share")
        {
            // Tall enough to show the whole page.
            window.Height = screen.StartsWith("new-", StringComparison.Ordinal) ? 1320 : 1080;
        }

        var frame = window.CaptureRenderedFrame();

        frame.Should().NotBeNull();
        if (Environment.GetEnvironmentVariable("TIDHOLD_SCREENSHOTS") is { Length: > 0 } folder)
        {
            frame.Save(Path.Combine(Directory.CreateDirectory(folder).FullName, $"{screen}-{language}-{(isDark ? "dark" : "light")}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }

        window.Close();
    });

    private static ShellViewModel PageOf(int index)
    {
        var shell = SampleData.SeveralShell;
        shell.Select(index);
        return shell;
    }
}
