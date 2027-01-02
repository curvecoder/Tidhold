using Avalonia.Controls;

namespace Tidhold.Sync.Desktop.Icons;

/// <summary>The icon of Tidhold Sync, for the window and near the clock. Its mark tells it from Tidhold installed from the browser.</summary>
internal static class AppIcon
{
    public static WindowIcon Create()
    {
        var name = OperatingSystem.IsWindows() ? "app.ico" : "app.png";
        using var file = typeof(AppIcon).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"The program was built without {name}.");
        return new WindowIcon(file);
    }
}
