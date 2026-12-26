using System.Globalization;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Styling;
using AwesomeAssertions;
using Tidhold.Sync.Desktop.Design;
using Tidhold.Sync.Desktop.Shell;

namespace Tidhold.Sync.Desktop.Tests;

public sealed class ScreenshotTests
{
    private static readonly Dictionary<string, Func<ShellViewModel>> Screens = new(StringComparer.Ordinal)
    {
        ["main"] = () => SampleData.Shell,
        ["moving"] = () => SampleData.MovingShell,
        ["comparing"] = () => SampleData.ComparingShell,
        ["offline"] = () => SampleData.OfflineShell,
        ["sign-in"] = () => SampleData.UnlinkedShell,
        ["review"] = () => PageOf(1),
        ["settings"] = () => PageOf(2),
        ["update"] = () => SampleData.UpdateShell,
    };

    [Theory]
    [InlineData("main", "fr", false)]
    [InlineData("main", "fr", true)]
    [InlineData("main", "en", false)]
    [InlineData("moving", "fr", false)]
    [InlineData("moving", "fr", true)]
    [InlineData("moving", "en", false)]
    [InlineData("comparing", "fr", false)]
    [InlineData("comparing", "fr", true)]
    [InlineData("comparing", "en", false)]
    [InlineData("offline", "fr", false)]
    [InlineData("offline", "fr", true)]
    [InlineData("offline", "en", false)]
    [InlineData("sign-in", "fr", false)]
    [InlineData("sign-in", "fr", true)]
    [InlineData("sign-in", "en", false)]
    [InlineData("review", "fr", false)]
    [InlineData("review", "fr", true)]
    [InlineData("review", "en", false)]
    [InlineData("settings", "fr", false)]
    [InlineData("settings", "fr", true)]
    [InlineData("settings", "en", false)]
    [InlineData("update", "fr", false)]
    public Task MainWindow_WithSampleData_IsDrawn(string screen, string language, bool isDark) => WithoutScreen.RunAsync(() =>
    {
        var application = (App)(Application.Current ?? throw new InvalidOperationException("The session starts the application."));
        application.ShowIn(CultureInfo.GetCultureInfo(language));
        application.RequestedThemeVariant = isDark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow { DataContext = Screens[screen]() };
        window.Show();
        if (string.Equals(screen, "settings", StringComparison.Ordinal))
        {
            // Tall enough to show the whole page.
            window.Height = 1080;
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
        var shell = SampleData.Shell;
        shell.Select(index);
        return shell;
    }
}
