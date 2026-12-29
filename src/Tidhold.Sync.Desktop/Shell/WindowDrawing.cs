using Avalonia;

namespace Tidhold.Sync.Desktop.Shell;

/// <summary>
/// Who draws the window: the processor, or the graphics card. The card needs about as much memory as all the rest of the
/// application, for a window that is nearly always closed.
/// </summary>
internal static class WindowDrawing
{
    public static Win32PlatformOptions OnWindows(bool usesGraphicsCard) =>
        usesGraphicsCard ? new() : new() { RenderingMode = [Win32RenderingMode.Software] };

    public static X11PlatformOptions OnLinux(bool usesGraphicsCard) =>
        usesGraphicsCard ? new() : new() { RenderingMode = [X11RenderingMode.Software] };
}
