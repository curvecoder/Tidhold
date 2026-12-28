using Tidhold.Sync.Desktop.Icons;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Local;

namespace Tidhold.Sync.Desktop.Features.Folders;

/// <summary>A pattern of what is left out, in the list.</summary>
public sealed class FilterRow
{
    internal FilterRow(ExclusionFilter filter) => Filter = filter;

    public string Pattern => Filter.Pattern;

    /// <summary>Whether it is about files or folders, in the language of the interface.</summary>
    public string Kind => UserText.Of(Filter.IsFolder ? "folders.filterFolders" : "folders.filterFiles");

    public IconKind Icon => Filter.IsFolder ? IconKind.Folder : IconKind.File;

    /// <summary>What a screen reader says of its button.</summary>
    public string RemoveLabel => UserText.Of("folders.filterRemove", Pattern);

    internal ExclusionFilter Filter { get; }
}
