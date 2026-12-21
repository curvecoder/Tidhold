namespace Tidhold.Server.Previews;

/// <summary>
/// File name extensions the browser plays or shows as they are, with the content type they are sent with, keyed by extension
/// under <c>Tidhold:MediaTypes</c> (ADR 0033). A configured value replaces the default, an empty value removes the extension.
/// Only images, videos and sounds belong here: a type a browser runs as a page or a script, like HTML or SVG, must never be added.
/// </summary>
internal sealed class MediaTypesOptions
{
    public const string SectionName = "Tidhold:MediaTypes";

    public Dictionary<string, string> Types { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".avif"] = "image/avif",
        [".mp4"] = "video/mp4",
        [".m4v"] = "video/mp4",
        [".webm"] = "video/webm",
        [".mov"] = "video/quicktime",
        [".mp3"] = "audio/mpeg",
        [".m4a"] = "audio/mp4",
        [".ogg"] = "audio/ogg",
        [".opus"] = "audio/ogg",
        [".flac"] = "audio/flac",
        [".wav"] = "audio/wav",
    };

    /// <summary>The content type of a file name, or nothing when the browser must download it instead.</summary>
    public string? TypeOf(string name)
    {
        var extension = Path.GetExtension(name);
        return extension.Length > 1 && Types.TryGetValue(extension, out var type) && IsPlayable(type) ? type : null;
    }

    /// <summary>Whether a configured type is one the browser shows or plays without running it.</summary>
    public static bool IsPlayable(string type) =>
        (type.StartsWith("image/", StringComparison.OrdinalIgnoreCase) || type.StartsWith("video/", StringComparison.OrdinalIgnoreCase) || type.StartsWith("audio/", StringComparison.OrdinalIgnoreCase))
        && !type.Contains("svg", StringComparison.OrdinalIgnoreCase);
}
