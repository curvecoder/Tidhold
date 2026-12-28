using Tidhold.Sync.Desktop.Icons;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Local;

namespace Tidhold.Sync.Desktop.Features.Review;

/// <summary>A file or a folder about to be left out, before the user confirms.</summary>
public sealed class ExclusionLine
{
    private readonly (string Folder, string Remote) _places;

    internal ExclusionLine(ISyncLink link, IReadOnlyList<ExclusionFilter> filters, IconKind icon) =>
        (Link, _places, Filters, Icon) = (link.Name, (link.Profile.Folder, link.Profile.RemoteFolder), filters, icon);

    /// <summary>The filter that will do it, as the page of the folders shows it.</summary>
    public string Pattern => Filters[0].Pattern;

    public IconKind Icon { get; }

    internal string Link { get; }

    internal IReadOnlyList<ExclusionFilter> Filters { get; }

    /// <summary>Whether the link still goes with the folders its path was read in.</summary>
    internal bool IsAbout(ISyncLink link) =>
        string.Equals(link.Name, Link, StringComparison.Ordinal) && _places == (link.Profile.Folder, link.Profile.RemoteFolder);
}
