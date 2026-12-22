using Microsoft.Net.Http.Headers;

namespace Tidhold.Server.Files;

/// <summary>
/// The entity tag of a file or folder, the same in a download, a HEAD and a PROPFIND. It is made of the last write time and
/// the length: every upload publishes a new file, written at another time, so a change of content changes the tag (ADR 0044).
/// </summary>
internal static class FileEntityTag
{
    /// <summary>The quoted tag of an entry last written at <paramref name="modifiedAt"/>, with no length for a folder.</summary>
    public static string TextOf(DateTimeOffset modifiedAt, long? length) => $"\"{modifiedAt.UtcTicks:x}-{length ?? 0:x}\"";

    /// <summary>The strong tag of an entry as the disk describes it now.</summary>
    public static EntityTagHeaderValue Of(FileSystemInfo entry) =>
        new(TextOf(new DateTimeOffset(entry.LastWriteTimeUtc, TimeSpan.Zero), entry is FileInfo file ? file.Length : null));

    /// <summary>The tag of the file or folder at <paramref name="fullPath"/>, or null when there is none.</summary>
    public static EntityTagHeaderValue? Find(string fullPath)
    {
        // Exists reads the entry once and keeps what it read, so a file removed meanwhile cannot make Length throw.
        var file = new FileInfo(fullPath);
        if (file.Exists)
        {
            return Of(file);
        }

        var folder = new DirectoryInfo(fullPath);
        return folder.Exists ? Of(folder) : null;
    }
}
