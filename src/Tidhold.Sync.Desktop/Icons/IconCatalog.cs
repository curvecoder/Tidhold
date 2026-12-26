using System.Text.Json;
using Avalonia.Media;

namespace Tidhold.Sync.Desktop.Icons;

/// <summary>One shape of an icon: the part it paints, its path on a 24-unit grid, and the width of a line.</summary>
internal sealed record IconShape(string Part, Geometry Path, double Width);

/// <summary>The drawings and the file kinds written from the site.</summary>
internal static class IconCatalog
{
    private const double LineWidth = 2;
    private const double DetailLineWidth = 1.6;

    private static readonly Lazy<(IReadOnlyDictionary<IconKind, IconShape[]> Shapes, IReadOnlyDictionary<string, IconKind> Kinds)> Content = new(Read);

    public static IReadOnlyList<IconShape> ShapesOf(IconKind kind) => Content.Value.Shapes[kind];

    /// <summary>The icon the site gives to a file of this name.</summary>
    public static IconKind OfFile(string name)
    {
        // A name starting with a dot, such as ".hidden", has no extension.
        var dot = name.LastIndexOf('.');
        return dot > 0 && Content.Value.Kinds.TryGetValue(name[(dot + 1)..], out var kind) ? kind : IconKind.File;
    }

    private static (IReadOnlyDictionary<IconKind, IconShape[]> Shapes, IReadOnlyDictionary<string, IconKind> Kinds) Read()
    {
        using var stream = typeof(IconCatalog).Assembly.GetManifestResourceStream("icons.json")
            ?? throw new InvalidOperationException("The application was built without icons.json, which holds its icons.");
        using var json = JsonDocument.Parse(stream);
        var shapes = json.RootElement.GetProperty("shapes").EnumerateObject().ToDictionary(icon => KindOf(icon.Name), icon => icon.Value.EnumerateArray().Select(ReadShape).ToArray());
        var kinds = json.RootElement.GetProperty("kinds").EnumerateObject()
            .SelectMany(kind => kind.Value.EnumerateArray().Select(extension => (Extension: extension.GetString() ?? string.Empty, Kind: KindOf(kind.Name))))
            .ToDictionary(entry => entry.Extension, entry => entry.Kind, StringComparer.OrdinalIgnoreCase);
        return (shapes, kinds);
    }

    private static IconKind KindOf(string name) => Enum.Parse<IconKind>(name.Replace("-", string.Empty, StringComparison.Ordinal), ignoreCase: true);

    private static IconShape ReadShape(JsonElement shape)
    {
        var part = shape.GetProperty("part").GetString() ?? string.Empty;
        var usual = string.Equals(part, "line", StringComparison.Ordinal) ? LineWidth : DetailLineWidth;
        var width = shape.TryGetProperty("width", out var given) ? given.GetDouble() : usual;
        return new IconShape(part, Geometry.Parse(shape.GetProperty("d").GetString() ?? string.Empty), width);
    }
}
