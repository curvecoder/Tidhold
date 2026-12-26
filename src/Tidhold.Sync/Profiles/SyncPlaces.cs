namespace Tidhold.Sync.Profiles;

/// <summary>Folders where the client keeps its settings and its state, away from the files it synchronises.</summary>
/// <param name="Configuration">Settings and profiles.</param>
/// <param name="Data">State of each profile, which can be rebuilt.</param>
internal sealed record SyncPlaces(string Configuration, string Data)
{
    /// <summary>Variable that gathers both folders in one place, for a service without a home.</summary>
    public const string HomeVariable = "TIDHOLD_SYNC_HOME";

    private const string FolderName = "tidhold-sync";

    public string SettingsFile => Path.Combine(Configuration, "settings.json");

    public string Profiles => Path.Combine(Configuration, "profiles");

    public string ProfileFile(string name) => Path.Combine(Profiles, name + ".json");

    public string StateFolder(string name) => Path.Combine(Data, name);

    public static SyncPlaces OfThisUser() =>
        Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 } home
            ? new SyncPlaces(home, Path.Combine(home, "state"))
            : new SyncPlaces(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), FolderName),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), FolderName));
}
