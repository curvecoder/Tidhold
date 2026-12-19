namespace Tidhold.Server.Previews;

/// <summary>File name extensions that have a thumbnail or a preview, so that the interface asks only for those.</summary>
internal sealed record PreviewCapabilities(IReadOnlyList<string> ThumbnailExtensions, IReadOnlyList<string> PreviewExtensions);
