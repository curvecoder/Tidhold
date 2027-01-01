using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Local;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Features.Folders;

/// <summary>
/// Another computer with the same folder, and how its exclusions differ from those of this one, both ways (ADR 0080). Told
/// one way only, the user cannot know whether both lists are the same.
/// </summary>
public sealed partial class ComputerRow : ObservableObject
{
    private const int ShownNames = 5;

    private readonly IReadOnlyList<string> _there;
    private readonly IReadOnlyList<string> _here;

    /// <summary>Compares a computer with this one.</summary>
    /// <param name="other">What the other computer leaves out.</param>
    /// <param name="excluded">Files and folders left out here.</param>
    /// <param name="filters">Filters of this computer.</param>
    /// <param name="isOpen">Whether all the names are shown.</param>
    internal ComputerRow(ComputerChoices other, IReadOnlyCollection<string> excluded, IReadOnlyList<ExclusionFilter> filters, bool isOpen)
    {
        Missing = other.Beyond(excluded, filters);
        var extra = (other with { Excluded = [.. excluded], Filters = filters }).Beyond(other.Excluded, other.Filters);
        (_there, _here) = (NamesOf(Missing), NamesOf(extra));
        IsOpen = isOpen;
        IsSame = Missing.IsEmpty && extra.IsEmpty;
        Text = UserText.Of(IsSame ? "folders.sameAs" : "folders.differsFrom", other.Computer);
        Seen = other.SeenAt is { } seen ? UserText.Of("folders.listSeen", other.Computer, seen.LocalDateTime) : string.Empty;
        OnlyThere = Missing.IsEmpty ? string.Empty : UserText.Of("folders.onlyThere", other.Computer, OtherChoicesRow.CountOf(Missing));
        OnlyHere = extra.IsEmpty ? string.Empty : UserText.Of("folders.onlyHere", OtherChoicesRow.CountOf(extra));
    }

    /// <summary>What the other computer leaves out and this one does not.</summary>
    internal ComputerChoices Missing { get; }

    public string Text { get; }

    /// <summary>Whether both leave out the same.</summary>
    public bool IsSame { get; }

    /// <summary>When the other computer last told its list, or empty.</summary>
    public string Seen { get; }

    public bool HasSeen => Seen.Length > 0;

    /// <summary>How much only the other computer leaves out, or empty.</summary>
    public string OnlyThere { get; }

    public bool HasThere => OnlyThere.Length > 0;

    public string NamesThere => Show(_there);

    /// <summary>How much only this computer leaves out, or empty.</summary>
    public string OnlyHere { get; }

    public bool HasHere => OnlyHere.Length > 0;

    public string NamesHere => Show(_here);

    /// <summary>Whether all the names are shown, one on each line.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NamesThere), nameof(NamesHere), nameof(OpenLabel))]
    public partial bool IsOpen { get; private set; }

    /// <summary>Whether some names are hidden while it is closed.</summary>
    public bool CanOpen => Math.Max(_there.Count, _here.Count) > ShownNames;

    public string OpenLabel => UserText.Of(IsOpen ? "folders.showLess" : "folders.showAll");

    [RelayCommand]
    private void Open() => IsOpen = !IsOpen;

    private string Show(IReadOnlyList<string> names)
    {
        if (IsOpen)
        {
            return string.Join(Environment.NewLine, names);
        }

        return string.Join(", ", names.Take(ShownNames)) + (names.Count > ShownNames ? ", …" : string.Empty);
    }

    private static List<string> NamesOf(ComputerChoices choices) =>
        [.. choices.Filters.Select(filter => UserText.Of(filter.IsFolder ? "folders.filterOnFolders" : "folders.filterOnFiles", filter.Pattern)), .. choices.Excluded];
}
