namespace Tidhold.Server.Files;

/// <summary>Deletes a folder and its content without following the links found inside it.</summary>
internal static class FolderTreeRemover
{
    /// <summary>Removes the links below <paramref name="folder"/>, then the folder with what is left.</summary>
    /// <exception cref="IOException">An entry is held open or cannot be removed.</exception>
    /// <exception cref="UnauthorizedAccessException">The server lacks a permission.</exception>
    public static void Delete(string folder)
    {
        // A recursive delete removes a link without following it on Linux, but Windows refuses a junction inside the tree
        // ("access denied"); removing each link on its own first works on both, and never touches what a link points at.
        foreach (var link in LinksBelow(new DirectoryInfo(folder)).ToList())
        {
            link.Delete();
        }

        Directory.Delete(folder, recursive: true);
    }

    private static IEnumerable<FileSystemInfo> LinksBelow(DirectoryInfo folder)
    {
        foreach (var entry in folder.EnumerateFileSystemInfos())
        {
            if (entry.LinkTarget is not null || entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                yield return entry;
            }
            else if (entry is DirectoryInfo child)
            {
                foreach (var link in LinksBelow(child))
                {
                    yield return link;
                }
            }
        }
    }
}
