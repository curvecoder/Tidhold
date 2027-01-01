using CommunityToolkit.Mvvm.ComponentModel;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Features.Folders;

/// <summary>What another computer leaves out, and this one does not (ADR 0080).</summary>
public sealed partial class OtherChoicesRow : ObservableObject
{
    private const int ShownNames = 5;

    internal OtherChoicesRow(ComputerChoices choices)
    {
        Choices = choices;
        Text = UserText.Of("folders.other", choices.Computer, CountOf(choices));
        var names = choices.Filters.Select(filter => filter.Pattern).Concat(choices.Excluded).ToList();
        Names = string.Join(", ", names.Take(ShownNames)) + (names.Count > ShownNames ? ", …" : string.Empty);
    }

    internal ComputerChoices Choices { get; }

    public string Text { get; }

    /// <summary>The first of them.</summary>
    public string Names { get; }

    /// <summary>Whether the user takes them, where several are taken at once.</summary>
    [ObservableProperty]
    public partial bool IsTaken { get; set; } = true;

    /// <summary>How many files, folders and filters there are.</summary>
    internal static string CountOf(ComputerChoices choices)
    {
        var (items, filters) = (choices.Excluded.Count, choices.Filters.Count);
        var (files, patterns) = (Count(items, "folders.otherItem", "folders.otherItems"), Count(filters, "folders.otherFilter", "folders.otherFilters"));
        return items > 0 && filters > 0 ? UserText.Of("folders.otherBoth", files, patterns) : files + patterns;
    }

    private static string Count(int count, string one, string many) => count switch
    {
        0 => string.Empty,
        1 => UserText.Of(one),
        _ => UserText.Of(many, count),
    };
}
