using Microsoft.Extensions.Configuration;

namespace Tidhold.Sync.Profiles;

/// <summary>Reads the settings: those shipped with the program, then the user's file, then the environment.</summary>
internal static class SettingsLoader
{
    /// <summary>Name of the file shipped with the program, which lists every setting with its default.</summary>
    public const string ShippedFile = "tidhold-sync.json";

    /// <summary>Section of the settings in each file.</summary>
    public const string Section = "TidholdSync";

    public static SyncSettings Load(SyncPlaces places)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, ShippedFile), optional: false)
            .AddJsonFile(places.SettingsFile, optional: true)
            .AddEnvironmentVariables()
            .Build();
        var settings = configuration.GetSection(Section).Get<SyncSettings>(options => options.ErrorOnUnknownConfiguration = true) ?? new SyncSettings();
        return settings.FindProblem() is { } problem ? throw new InvalidDataException(problem) : settings;
    }
}
