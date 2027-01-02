using System.Text.Json.Nodes;
using Tidhold.Sync.Local;
using Tidhold.Sync.Remote;

namespace Tidhold.Sync.Profiles;

/// <summary>A linked folder as Tidhold keeps it. An older or newer application may have written it: anything may be missing.</summary>
/// <param name="Folder">Folder of that computer.</param>
/// <param name="RemoteFolder">Folder of Tidhold, or empty for all the files.</param>
internal sealed record SavedFolder(string? Folder, string? RemoteFolder)
{
    public Guid? Share { get; init; }

    public string? ShareLabel { get; init; }

    public IReadOnlyList<string>? Files { get; init; }

    public IReadOnlyList<string>? Excluded { get; init; }

    public IReadOnlyList<ExclusionFilter>? Filters { get; init; }

    public bool HasSameChoices { get; init; }

    /// <summary>Whether the others were added to it. It is linked first, and the folders below it may then be.</summary>
    public bool IsMain { get; init; }

    public static SavedFolder Of(SyncProfile profile) => new(profile.Folder, profile.RemoteFolder)
    {
        Share = profile.Share,
        ShareLabel = profile.ShareLabel,
        Files = profile.Files,
        Excluded = profile.ExcludedFolders,
        Filters = profile.Filters,
        HasSameChoices = profile.HasSameChoices,
        IsMain = profile.Main.Length == 0,
    };

    /// <summary>The same folder once everything that may be missing is there.</summary>
    public SavedFolder Complete() => this with
    {
        Folder = Folder ?? string.Empty,
        RemoteFolder = RemoteFolder ?? string.Empty,
        ShareLabel = PlainText.Of(ShareLabel ?? string.Empty),
        Files = [.. (Files ?? []).Where(file => !string.IsNullOrEmpty(file))],
        Excluded = [.. (Excluded ?? []).Select(path => string.Join('/', (path ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries))).Where(path => path.Length > 0)],
        Filters = [.. (Filters ?? []).Where(filter => filter is { Pattern.Length: > 0 })],
    };

    /// <summary>The filters as this application writes them. Written otherwise, one would be shown and leave nothing out.</summary>
    public IReadOnlyList<ExclusionFilter> ReadFilters(LocalNames names) => [.. (Filters ?? []).Select(filter => ExclusionFilter.Read(filter.Pattern, filter.IsFolder, names) ?? filter)];
}

/// <summary>The settings the user changes in the window. Those of the file alone, such as the place of the state, belong to one computer.</summary>
internal sealed record SavedSettings(string? Language = null, int? MaximumDeletions = null, int? MaximumDeletedPercent = null, bool? UseGraphicsCard = null, bool? ShowRecentChanges = null)
{
    public static SavedSettings Of(SyncSettings settings) =>
        new(settings.Language, settings.MaximumDeletions, settings.MaximumDeletedPercent, settings.UseGraphicsCard, settings.ShowRecentChanges);

    public int? ReadMaximumDeletions() => MaximumDeletions is >= 1 ? MaximumDeletions : null;

    public int? ReadMaximumDeletedPercent() => MaximumDeletedPercent is >= 1 and <= 100 ? MaximumDeletedPercent : null;

    /// <summary>The values that can be used, by the name of their setting. A wrong one would keep the application from starting.</summary>
    public IReadOnlyList<(string Name, JsonNode Value)> ReadUsable()
    {
        var found = new List<(string, JsonNode)>();
        Add(nameof(SyncSettings.Language), Language is { } language && new SyncSettings { Language = language }.FindProblem() is null ? JsonValue.Create(language) : null);
        Add(nameof(SyncSettings.MaximumDeletions), ReadMaximumDeletions() is { } most ? JsonValue.Create(most) : null);
        Add(nameof(SyncSettings.MaximumDeletedPercent), ReadMaximumDeletedPercent() is { } percent ? JsonValue.Create(percent) : null);
        Add(nameof(SyncSettings.UseGraphicsCard), UseGraphicsCard is { } isUsed ? JsonValue.Create(isUsed) : null);
        Add(nameof(SyncSettings.ShowRecentChanges), ShowRecentChanges is { } isShown ? JsonValue.Create(isShown) : null);
        return found;

        void Add(string name, JsonNode? value)
        {
            if (value is not null)
            {
                found.Add((name, value));
            }
        }
    }
}

/// <summary>What Tidhold keeps of a computer, to find it again once it is installed anew (ADR 0082).</summary>
/// <param name="Folders">Its linked folders.</param>
/// <param name="Settings">Its settings.</param>
internal sealed record SavedContent(IReadOnlyList<SavedFolder>? Folders, SavedSettings? Settings);

/// <summary>An account as it was at one moment. Read again later, it may be another one, whose password must not go with this content.</summary>
/// <param name="Profile">Its main link.</param>
/// <param name="Password">Its app password.</param>
internal sealed record KnownAccount(SyncProfile Profile, string Password);

/// <summary>A computer Tidhold keeps.</summary>
/// <param name="Id">Its number.</param>
/// <param name="Name">Its name.</param>
/// <param name="SeenAt">When it last told its folders.</param>
/// <param name="Folders">Its folders, with nothing missing.</param>
/// <param name="Settings">Its settings.</param>
internal sealed record SavedComputer(Guid Id, string Name, DateTimeOffset SeenAt, IReadOnlyList<SavedFolder> Folders, SavedSettings Settings);

/// <summary>A folder that could not be linked again, and why.</summary>
/// <param name="Folder">Folder of the computer.</param>
/// <param name="Problem">What is wrong, or null when the server or the disk failed.</param>
/// <param name="Failure">The failure of the server or of the disk, or null.</param>
internal sealed record NotRestored(string Folder, LinkProblem? Problem, Exception? Failure);
