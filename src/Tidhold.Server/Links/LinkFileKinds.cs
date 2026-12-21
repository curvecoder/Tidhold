using Tidhold.Server.Previews;

namespace Tidhold.Server.Links;

/// <summary>Which files of a link page show a thumbnail and which the browser plays. <paramref name="Media"/> is null when the link only offers downloads.</summary>
internal sealed record LinkFileKinds(IReadOnlyList<string> ThumbnailExtensions, MediaTypesOptions? Media)
{
    public bool HasThumbnail(string name) => ThumbnailExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);

    public bool CanPlay(string name) => Media?.TypeOf(name) is not null;
}
