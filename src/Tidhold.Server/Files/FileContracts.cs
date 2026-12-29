namespace Tidhold.Server.Files;

/// <summary>A file or a folder in a listing.</summary>
/// <param name="Name">Name of the entry.</param>
/// <param name="IsFolder">Whether the entry is a folder.</param>
/// <param name="Size">Size in bytes, null for a folder.</param>
/// <param name="ModifiedAt">Last write time.</param>
internal sealed record FileEntry(string Name, bool IsFolder, long? Size, DateTimeOffset ModifiedAt)
{
    public static FileEntry Of(FileSystemInfo info) =>
        new(info.Name, info is DirectoryInfo, info is FileInfo file ? file.Length : null, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero));
}

/// <summary>The content of a folder, folders first.</summary>
/// <param name="Path">Path of the folder, empty for the home.</param>
/// <param name="Entries">Its files and folders.</param>
/// <param name="Truncated">Whether the folder holds more entries than a listing returns.</param>
/// <param name="Access">What the user may do here: owner, manage, write or read.</param>
/// <param name="SingleFile">Whether this is a share of one file: nothing can be added, renamed, moved or deleted here.</param>
/// <param name="Protected">Whether the folder is protected for now: entries can be added, and none can be changed (ADR 0076).</param>
internal sealed record FolderListing(string Path, IReadOnlyList<FileEntry> Entries, bool Truncated, string Access, bool SingleFile, bool Protected);

/// <summary>A file or folder to move or rename.</summary>
/// <param name="From">Current path.</param>
/// <param name="To">New path. Its parent folder must exist.</param>
internal sealed record MoveRequest(string? From, string? To);

/// <summary>A folder to create.</summary>
/// <param name="Path">Path of the new folder. Its parent must exist.</param>
/// <summary>A folder to create. <paramref name="KeepExisting"/> answers 200 for a folder already there, as a folder upload needs.</summary>
internal sealed record FolderRequest(string? Path, bool KeepExisting = false);

/// <summary>What the interface's text editor may open (ADR 0044).</summary>
/// <param name="Extensions">Extensions of the files it opens, each starting with a dot.</param>
/// <param name="MaximumBytes">Largest file it opens, in bytes.</param>
internal sealed record TextEditorCapabilities(IReadOnlyList<string> Extensions, long MaximumBytes);
