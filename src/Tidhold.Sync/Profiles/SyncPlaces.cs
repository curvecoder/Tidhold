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

    /// <summary>
    /// End of the name of a link to a share, and of its file. A version from before the shares reads the other files only. It
    /// would take such a link for one of all the user's files, and mix them with those of someone else. A name the user gives
    /// holds no dot.
    /// </summary>
    public const string ShareEnd = ".share";

    private const string FileEnd = ".json";

    public string ProfileFile(string name) => Path.Combine(Profiles, name.EndsWith(ShareEnd, StringComparison.Ordinal) ? name : name + FileEnd);

    /// <summary>Files of all the links, with their names.</summary>
    public IReadOnlyList<(string Name, string File)> ProfileFiles() =>
        Directory.Exists(Profiles)
            ? [.. Directory.GetFiles(Profiles, "*" + FileEnd).Select(file => (Path.GetFileNameWithoutExtension(file), file))
                .Concat(Directory.GetFiles(Profiles, "*" + ShareEnd).Select(file => (Path.GetFileName(file), file)))
                .OrderBy(link => link.Item2, StringComparer.Ordinal)]
            : [];

    public string StateFolder(string name) => Path.Combine(Data, name);

    /// <summary>These places, with the state where the settings put it.</summary>
    public SyncPlaces With(SyncSettings settings) => settings.StateFolder.Length > 0 ? this with { Data = settings.StateFolder } : this;

    /// <summary>The places of the user who runs the program.</summary>
    /// <exception cref="InvalidOperationException">The user has no home, as for some services.</exception>
    public static SyncPlaces OfThisUser() =>
        Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 } home
            ? Of(home, Path.Combine(home, "state"))
            : Of(FolderOf(Environment.SpecialFolder.ApplicationData), FolderOf(Environment.SpecialFolder.LocalApplicationData));

    /// <summary>
    /// Refuses a relative place: the state would follow the folder the program is started from, and a new state takes the
    /// place of the old one without a word.
    /// </summary>
    public static SyncPlaces Of(string configuration, string data) =>
        Path.IsPathFullyQualified(configuration) && Path.IsPathFullyQualified(data)
            ? new SyncPlaces(configuration, data)
            : throw new InvalidOperationException($"There is no folder for the settings. Set the variable {HomeVariable} to the full path of one.");

    // Without a check: a folder that does not exist yet is made later, and .NET would otherwise answer with an empty text.
    private static string FolderOf(Environment.SpecialFolder folder) =>
        Path.Combine(Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify), FolderName);
}
