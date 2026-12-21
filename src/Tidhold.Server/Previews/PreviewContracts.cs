namespace Tidhold.Server.Previews;

/// <summary>File name extensions that have a thumbnail or a preview, so that the interface asks only for those.</summary>
/// <param name="MediaTypes">Extensions the browser shows or plays, with their content type.</param>
internal sealed record PreviewCapabilities(IReadOnlyList<string> ThumbnailExtensions, IReadOnlyList<string> PreviewExtensions, IReadOnlyDictionary<string, string> MediaTypes);
