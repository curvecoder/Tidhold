using System.Globalization;
using Avalonia;
using Avalonia.Markup.Xaml;
using LocaleForge.Localization;

namespace Tidhold.Sync.Desktop;

/// <summary>The application: the look of the site and its texts.</summary>
public sealed partial class App : Application
{
    // Next to this assembly rather than to the program: the previewer of Visual Studio runs from a folder of its own.
    private static string LocalesFolder => Path.Combine(Path.GetDirectoryName(typeof(App).Assembly.Location) is { Length: > 0 } folder ? folder : AppContext.BaseDirectory, "Locales", "sync");

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        ShowIn(CultureInfo.CurrentUICulture);
    }

    /// <summary>What to run once the application is ready. Null in the previewer and in the tests.</summary>
    internal Action<App>? OnReady { get; init; }

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        OnReady?.Invoke(this);
    }

    /// <summary>Puts the texts of a language in the resources, where the views read them, so open views change at once.</summary>
    public void ShowIn(CultureInfo culture)
    {
        // English for a system whose language has no text, or that has none set, as many a Linux.
        var language = File.Exists(Path.Combine(LocalesFolder, culture.TwoLetterISOLanguageName + ".json")) ? culture.TwoLetterISOLanguageName : "en";
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentCulture = culture;
        foreach (var text in new JsonStringLocalizer(LocalesFolder).GetAllStrings(includeParentCultures: true))
        {
            Resources[text.Name] = text.Value;
        }
    }
}
