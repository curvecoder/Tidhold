using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using AwesomeAssertions;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Tests;

/// <summary>The application keeps the colours of the site, and says everything in each language.</summary>
public sealed partial class SiteLikenessTests
{
    private static readonly string[] Languages = ["en", "fr"];

    [Fact]
    public Task Colours_WhenComparedWithTheSite_AreTheSame() => WithoutScreen.RunAsync(() =>
    {
        var application = Application.Current ?? throw new InvalidOperationException("The session starts the application.");
        var declared = Colour().Matches(File.ReadAllText(Path.Combine(Solution, "web", "src", "app.css"))).ToList();

        declared.Should().HaveCountGreaterThan(20);
        foreach (var colour in declared)
        {
            var name = string.Concat(colour.Groups["name"].Value.Split('-').Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
            ColourOf(application, name, ThemeVariant.Light).Should().Be(Read(colour.Groups["light"].Value), $"{name} is that of the site in light");
            ColourOf(application, name, ThemeVariant.Dark).Should().Be(Read(colour.Groups["dark"].Value), $"{name} is that of the site in dark");
        }
    });

    [Fact]
    public void Texts_WhenBothLanguagesAreCompared_HaveTheSameKeysAndPlaces()
    {
        var (english, french) = (Texts("en"), Texts("fr"));

        french.Keys.Should().BeEquivalentTo(english.Keys);
        foreach (var (key, text) in english)
        {
            Place().Matches(french[key]).Select(place => place.Value).Distinct(StringComparer.Ordinal)
                .Should().BeEquivalentTo(Place().Matches(text).Select(place => place.Value).Distinct(StringComparer.Ordinal), key);
        }
    }

    [Fact]
    public void Texts_WhenAScreenOrTheCodeNamesOne_HoldIt()
    {
        var sources = Directory.EnumerateFiles(Path.Combine(Solution, "src", "Tidhold.Sync.Desktop"), "*.*", SearchOption.AllDirectories)
            .Where(file => file.EndsWith(".cs", StringComparison.Ordinal) || file.EndsWith(".axaml", StringComparison.Ordinal)).Select(File.ReadAllText).ToList();
        var named = sources.SelectMany(source => Key().Matches(source)).Select(key => key.Groups["key"].Value);
        var told = Enum.GetNames<LinkProblemKind>().Select(kind => "problem." + Camel(kind))
            .Concat(Enum.GetNames<ServerProblem>().Select(kind => "problem.server" + kind))
            .Concat(Enum.GetNames<SyncProblemKind>().Select(kind => "reason." + Camel(kind)));

        foreach (var texts in Languages.Select(Texts))
        {
            named.Concat(told).Where(key => !texts.ContainsKey(key)).Should().BeEmpty();
            texts.Keys.Where(key => !named.Concat(told).Contains(key, StringComparer.Ordinal)).Should().BeEmpty("a text nobody shows is a leftover");
        }
    }

    // Installed from the browser, Tidhold stands beside Tidhold Sync on the same computer: people opened the wrong one.
    [Fact]
    public void Icon_WhenComparedWithTheSite_HasItsFolderAndAMarkOfItsOwn()
    {
        var site = File.ReadAllText(Path.Combine(Solution, "web", "public", "favicon.svg"));
        var icons = Path.Combine(Solution, "src", "Tidhold.Sync.Desktop", "Icons");
        var folder = site[site.IndexOf("<path", StringComparison.Ordinal)..(site.IndexOf("/>", StringComparison.Ordinal) + 2)];

        foreach (var drawing in new[] { "app.svg", "app-small.svg" }.Select(name => File.ReadAllText(Path.Combine(icons, name))))
        {
            drawing.Should().Contain(folder).And.Contain("<circle");
        }

        File.ReadAllBytes(Path.Combine(icons, "app.png")).Should().NotEqual(File.ReadAllBytes(Path.Combine(Solution, "web", "public", "icons", "icon-512.png")));
    }

    private static string Solution
    {
        get
        {
            var folder = new DirectoryInfo(Environment.GetEnvironmentVariable("TIDHOLD_SOLUTION") ?? SourceFolder());
            while (!File.Exists(Path.Combine(folder.FullName, "Tidhold.slnx")))
            {
                folder = folder.Parent ?? throw new InvalidOperationException("The tests run outside the repository.");
            }

            return folder.FullName;
        }
    }

    private static string SourceFolder([System.Runtime.CompilerServices.CallerFilePath] string file = "") => Path.GetDirectoryName(file) ?? file;

    private static string Camel(string name) => char.ToLowerInvariant(name[0]) + name[1..];

    private static Color ColourOf(Application application, string name, ThemeVariant theme) =>
        application.TryGetResource(name, theme, out var brush) && brush is ISolidColorBrush solid ? solid.Color : throw new InvalidOperationException($"{name} is not a colour of the application.");

    private static Color Read(string css)
    {
        if (Rgb().Match(css) is not { Success: true } rgb)
        {
            return Color.Parse(css);
        }

        byte Part(string group) => byte.Parse(rgb.Groups[group].Value, CultureInfo.InvariantCulture);
        return new Color((byte)Math.Round(Part("alpha") * 2.55), Part("red"), Part("green"), Part("blue"));
    }

    private static Dictionary<string, string> Texts(string language)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(Solution, "src", "Tidhold.Sync.Desktop", "Locales", language + ".json")));
        return json.RootElement.EnumerateObject()
            .SelectMany(group => group.Value.EnumerateObject().Select(text => (Key: $"{group.Name}.{text.Name}", Text: text.Value.GetString() ?? string.Empty)))
            .ToDictionary(text => text.Key, text => text.Text, StringComparer.Ordinal);
    }

    [GeneratedRegex(@"^\s*--(?<name>[a-z-]+): light-dark\((?<light>#\w+|rgb\([^)]*\)), (?<dark>#\w+|rgb\([^)]*\))\);", RegexOptions.Multiline | RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex Colour();

    [GeneratedRegex(@"rgb\((?<red>\d+) (?<green>\d+) (?<blue>\d+) / (?<alpha>\d+)%\)", RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex Rgb();

    [GeneratedRegex(@"\{\d", RegexOptions.None, 1000)]
    private static partial Regex Place();

    [GeneratedRegex(@"[""\s](?<key>(nav|overview|folders|state|change|attention|progress|size|signIn|restore|review|settings|problem|tray|waiting)\.[a-zA-Z]+)[""}]", RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex Key();
}
