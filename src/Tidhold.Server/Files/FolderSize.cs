namespace Tidhold.Server.Files;

/// <summary>Measures the bytes a folder holds without following the links inside it.</summary>
internal static class FolderSize
{
    /// <summary>Sum of the file lengths below <paramref name="folder"/>, and 0 when it does not exist.</summary>
    public static long Measure(string folder, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(folder))
        {
            return 0;
        }

        var total = 0L;
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true }))
        {
            // A large home takes a while to walk: a client that left must not keep the disk busy.
            cancellationToken.ThrowIfCancellationRequested();
            total += LengthOf(file);
        }

        return total;
    }

    // Linux reads the length only when it is asked for: a file deleted during the walk no longer counts.
    private static long LengthOf(FileInfo file)
    {
        try
        {
            return file.Length;
        }
        catch (FileNotFoundException)
        {
            return 0;
        }
    }
}
