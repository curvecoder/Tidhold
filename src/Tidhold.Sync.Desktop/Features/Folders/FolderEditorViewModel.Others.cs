using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Local;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Features.Folders;

/// <summary>What the other computers of the account leave out of the same folder (ADR 0080).</summary>
public sealed partial class FolderEditorViewModel
{
    // Kept while the page is open, for the folder they are about: the user goes back and forth between names.
    private readonly Dictionary<(Guid? Share, string Folder), IReadOnlyList<ComputerChoices>> _known = [];
    private IReadOnlyList<ComputerChoices> _choices = [];

    /// <summary>Those that leave out more than this link.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOthers))]
    public partial IReadOnlyList<OtherChoicesRow> Others { get; private set; } = [];

    public bool HasOthers => Others.Count > 0;

    /// <summary>Whether the link leaves out the same as those of the other computers that say so too.</summary>
    [ObservableProperty]
    public partial bool HasSameChoices { get; set; }

    // What the user had in sight. A later change is told again.
    private DateTimeOffset ChoicesSeenAt => _choices.Select(choices => choices.ChangedAt).DefaultIfEmpty().Max();

    private async Task ReadOthersAsync(RemoteTree? content, string remote)
    {
        var key = (Share, remote);
        if (content is null)
        {
            _choices = [];
        }
        else if (!_known.TryGetValue(key, out var known))
        {
            known = await IsInTidholdAsync(remote).ConfigureAwait(true) ? await _host.ReadChoicesAsync(remote, key.Share, CancellationToken.None).ConfigureAwait(true) : [];
            _known[key] = known;
            if (!ReferenceEquals(content, _content))
            {
                return;
            }

            _choices = known;
        }
        else
        {
            _choices = known;
        }

        ShowOthers();
    }

    // Half a name being typed is no folder, and the server is not asked about it.
    private async Task<bool> IsInTidholdAsync(string remote) =>
        remote.Length == 0
            ? MayFollowAll || Share is not null
            : (await ReadSpaceAsync(RemoteTree.ParentOf(remote)).ConfigureAwait(true)).Any(entry => entry.IsFolder && string.Equals(entry.Path, remote, StringComparison.OrdinalIgnoreCase));

    private void ShowOthers()
    {
        var own = _link?.Profile.ChoicesId ?? Guid.Empty;
        Others = [.. _choices.Where(choices => choices.Id != own).Select(choices => choices.Beyond(_leftOut, Filters.Read())).Where(choices => !choices.IsEmpty).Select(choices => new OtherChoicesRow(choices))];
    }

    // Shown in the lists below, where the user may take some of it back before saving.
    [RelayCommand]
    private void TakeOthers(OtherChoicesRow row)
    {
        _leftOut.UnionWith(row.Choices.Excluded);
        Filters.Add(row.Choices.Filters);
        RefreshContent();
        ShowOthers();
    }
}
