using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Local;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Features.Folders;

/// <summary>What the other computers of the account leave out of the same folder (ADR 0080).</summary>
public sealed partial class FolderEditorViewModel
{
    // Kept while the page is open, for the folder they are about: the user goes back and forth between names.
    private readonly Dictionary<(Guid? Share, string Folder), IReadOnlyList<ComputerChoices>> _known = [];

    // Null when the server could not tell: nothing may look the same then.
    private IReadOnlyList<ComputerChoices>? _choices = [];

    // Whether the folder is one Tidhold has: there is nothing to say of half a name.
    private bool _isAsked;

    // What was taken from another computer for the folder in sight.
    private readonly List<ComputerChoices> _taken = [];

    /// <summary>The other computers that have this folder, compared with the lists of the page.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOthers))]
    public partial IReadOnlyList<ComputerRow> Others { get; private set; } = [];

    public bool HasOthers => Others.Count > 0;

    /// <summary>Whether Tidhold has the list this computer saved, or empty for a folder that is not linked yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOwnList))]
    public partial string OwnList { get; private set; } = string.Empty;

    public bool HasOwnList => OwnList.Length > 0;

    /// <summary>Why there is nothing to compare with, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOthersNotice))]
    public partial string OthersNotice { get; private set; } = string.Empty;

    public bool HasOthersNotice => OthersNotice.Length > 0;

    /// <summary>Whether the link leaves out the same as those of the other computers that say so too.</summary>
    [ObservableProperty]
    public partial bool HasSameChoices { get; set; }

    // What the user had in sight. A later change is told again.
    private DateTimeOffset ChoicesSeenAt => (_choices ?? []).Select(choices => choices.ChangedAt).DefaultIfEmpty().Max();

    private async Task ReadOthersAsync(RemoteTree? content, string remote)
    {
        var (isAsked, choices) = (false, (IReadOnlyList<ComputerChoices>?)[]);
        try
        {
            var known = content is null ? null : await FindInTidholdAsync(remote).ConfigureAwait(true);
            isAsked = known is not null;
            choices = known is null ? [] : await FindChoicesAsync((Share, known)).ConfigureAwait(true);
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            (isAsked, choices) = (true, null);
            Tell(exception);
        }

        // Another folder was typed meanwhile, and its lists are on their way.
        if (ReferenceEquals(content, _content))
        {
            (_isAsked, _choices) = (isAsked, choices);
            ShowOthers();
        }
    }

    private async Task<IReadOnlyList<ComputerChoices>?> FindChoicesAsync((Guid? Share, string Folder) place)
    {
        if (!_known.TryGetValue(place, out var known) && await _host.ReadChoicesAsync(place.Folder, place.Share, CancellationToken.None).ConfigureAwait(true) is { } read)
        {
            _known[place] = known = read;
        }

        return known;
    }

    // The name Tidhold gives the folder, whatever the case it was typed in. Half a name being typed is no folder, and the
    // server is not asked about it.
    private async Task<string?> FindInTidholdAsync(string remote)
    {
        if (remote.Length == 0)
        {
            return MayFollowAll || Share is not null ? remote : null;
        }

        var found = (await ReadSpaceAsync(RemoteTree.ParentOf(remote)).ConfigureAwait(true)).Where(entry => entry.IsFolder && string.Equals(entry.Path, remote, StringComparison.OrdinalIgnoreCase)).Select(entry => entry.Path).ToList();
        return found.Contains(remote, StringComparer.Ordinal) ? remote : found.FirstOrDefault();
    }

    private void ShowOthers()
    {
        var own = _link?.Profile.ChoicesId ?? Guid.Empty;
        var opened = Others.Where(row => row.IsOpen).Select(row => row.Missing.Id).ToHashSet();
        var filters = Filters.Read();
        Others = [.. (_choices ?? []).Where(choices => choices.Id != own).Select(choices => new ComputerRow(choices, _leftOut, filters, opened.Contains(choices.Id)))];
        OwnList = _isAsked && _choices is not null && _link is { Profile: var profile } && string.Equals(RemoteFolder.Trim().Trim('/'), profile.RemoteFolder, StringComparison.Ordinal)
            ? TellOwnList(profile, _choices.FirstOrDefault(choices => choices.Id == own))
            : string.Empty;
        OthersNotice = (_isAsked, _choices) switch
        {
            (false, _) => string.Empty,
            (_, null) => UserText.Of("folders.othersUnknown"),
            _ => HasOthers ? string.Empty : UserText.Of("folders.noOthers"),
        };
    }

    // The list that was saved, not the one being changed in the page.
    private static string TellOwnList(SyncProfile profile, ComputerChoices? told)
    {
        if (told is null || !told.IsSameAs(profile))
        {
            return UserText.Of("folders.ownUnknown");
        }

        return told.SeenAt is { } seen ? UserText.Of("folders.ownSeen", seen.LocalDateTime) : UserText.Of("folders.ownKnown");
    }

    // Shown in the lists below, where the user may take some of it back before saving.
    [RelayCommand]
    private void TakeOthers(ComputerRow row)
    {
        _taken.Add(row.Missing);
        _leftOut.UnionWith(row.Missing.Excluded);
        Filters.Add(row.Missing.Filters);
        RefreshContent();
    }

    // They are about the folder they were taken for. Kept, they would go with a folder that has nothing of them.
    private void ForgetTaken()
    {
        if (_taken.Count == 0)
        {
            return;
        }

        var taken = _taken.ToList();
        _taken.Clear();
        _leftOut.ExceptWith(taken.SelectMany(choices => choices.Excluded));
        Filters.Remove([.. taken.SelectMany(choices => choices.Filters)]);
    }
}
