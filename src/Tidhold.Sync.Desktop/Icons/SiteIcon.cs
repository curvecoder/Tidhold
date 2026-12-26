using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Tidhold.Sync.Desktop.Icons;

/// <summary>Draws an icon of the site as its Icon component does. The size is the width of the control, 20 by default.</summary>
public sealed class SiteIcon : Control
{
    public static readonly StyledProperty<IconKind> KindProperty = AvaloniaProperty.Register<SiteIcon, IconKind>(nameof(Kind));
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<SiteIcon>();
    public static readonly StyledProperty<IBrush?> DetailProperty = AvaloniaProperty.Register<SiteIcon, IBrush?>(nameof(Detail));

    private const double Grid = 24;
    private const double DefaultSize = 20;
    private const double SoftOpacity = 0.5;
    private const double SoftDetailOpacity = 0.3;

    static SiteIcon() => AffectsRender<SiteIcon>(KindProperty, ForegroundProperty, DetailProperty);

    public IconKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <summary>The hue of the icon. Without a style that gives one, the colour of the text around it.</summary>
    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>The colour of the details drawn over the hue.</summary>
    public IBrush? Detail
    {
        get => GetValue(DetailProperty);
        set => SetValue(DetailProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        using var scale = context.PushTransform(Matrix.CreateScale(Bounds.Width / Grid, Bounds.Height / Grid));
        foreach (var shape in IconCatalog.ShapesOf(Kind))
        {
            Draw(context, shape);
        }
    }

    protected override Size MeasureOverride(Size availableSize) => new(DefaultSize, DefaultSize);

    private void Draw(DrawingContext context, IconShape shape)
    {
        var brush = shape.Part.StartsWith("detail", StringComparison.Ordinal) ? Detail : Foreground;
        if (shape.Part.EndsWith("line", StringComparison.Ordinal))
        {
            context.DrawGeometry(null, new Pen(brush, shape.Width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), shape.Path);
            return;
        }

        var opacity = shape.Part switch
        {
            "soft" => SoftOpacity,
            "detail-soft" => SoftDetailOpacity,
            _ => 1,
        };
        using var soft = context.PushOpacity(opacity);
        context.DrawGeometry(brush, null, shape.Path);
    }
}
