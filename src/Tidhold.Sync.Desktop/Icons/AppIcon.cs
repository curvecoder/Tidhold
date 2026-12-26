using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Tidhold.Sync.Desktop.Icons;

/// <summary>The folder of Tidhold as the icon of the window and near the clock.</summary>
internal static class AppIcon
{
    private const int Size = 64;

    public static WindowIcon Create(IBrush hue)
    {
        var icon = new SiteIcon { Kind = IconKind.Folder, Foreground = hue, Detail = Brushes.White, Width = Size, Height = Size };
        icon.Measure(new Size(Size, Size));
        icon.Arrange(new Rect(0, 0, Size, Size));
        using var bitmap = new RenderTargetBitmap(new PixelSize(Size, Size));
        bitmap.Render(icon);
        using var file = new MemoryStream();
        bitmap.Save(file, new PngBitmapEncoderOptions());
        file.Position = 0;
        return new WindowIcon(file);
    }
}
