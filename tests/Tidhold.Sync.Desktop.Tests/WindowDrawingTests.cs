using Avalonia;
using AwesomeAssertions;
using Tidhold.Sync.Desktop.Shell;
using Xunit;

namespace Tidhold.Sync.Desktop.Tests;

public sealed class WindowDrawingTests
{
    [Fact]
    public void OnWindows_WhenTheGraphicsCardIsNotUsed_DrawsWithTheProcessorOnly() =>
        WindowDrawing.OnWindows(usesGraphicsCard: false).RenderingMode.Should().Equal(Win32RenderingMode.Software);

    [Fact]
    public void OnLinux_WhenTheGraphicsCardIsNotUsed_DrawsWithTheProcessorOnly() =>
        WindowDrawing.OnLinux(usesGraphicsCard: false).RenderingMode.Should().Equal(X11RenderingMode.Software);

    [Fact]
    public void Drawing_WhenTheGraphicsCardIsUsed_FallsBackToTheProcessorWhenItFails()
    {
        WindowDrawing.OnWindows(usesGraphicsCard: true).RenderingMode.Should().HaveCountGreaterThan(1).And.EndWith(Win32RenderingMode.Software);
        WindowDrawing.OnLinux(usesGraphicsCard: true).RenderingMode.Should().HaveCountGreaterThan(1).And.EndWith(X11RenderingMode.Software);
    }
}
