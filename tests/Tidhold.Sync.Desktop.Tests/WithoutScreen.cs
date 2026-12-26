using Avalonia;
using Avalonia.Headless;

namespace Tidhold.Sync.Desktop.Tests;

/// <summary>One application without a screen for all the tests, drawing as on a real one.</summary>
internal static class WithoutScreen
{
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(WithoutScreen));

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    public static Task RunAsync(Action test) => Session.Dispatch(test, TestContext.Current.CancellationToken);
}
