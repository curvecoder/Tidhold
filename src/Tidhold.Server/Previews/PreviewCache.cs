using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Previews;

/// <summary>Where thumbnails and converted documents are kept on disk, and how each cache is kept within its size.</summary>
internal sealed class PreviewCache(IOptions<PreviewsOptions> options, IOptions<StorageOptions> storage, TimeProvider timeProvider)
{
    public const string Thumbnails = "thumbnails";

    public const string Documents = "documents";

    /// <summary>Folders where each thumbnail or conversion runs on a copy of its source (ADR 0018).</summary>
    public const string Work = "work";

    public string Root => string.IsNullOrWhiteSpace(options.Value.CacheDirectory)
        ? Path.Combine(storage.Value.DataDirectory, "cache")
        : options.Value.CacheDirectory;

    public DirectoryInfo Folder(string kind) => new(Path.Combine(Root, kind));

    /// <summary>
    /// The cache file made from <paramref name="source"/>. Its name changes with the source's path, last write time and
    /// length and with <paramref name="variant"/> (the settings that shape the result), so a changed or moved file never
    /// gets an old result.
    /// </summary>
    public string PathOf(string kind, FileInfo source, string variant, string extension)
    {
        var key = $"{source.FullName}|{source.LastWriteTimeUtc.Ticks}|{source.Length}|{variant}";
        var name = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(Folder(kind).FullName, name + extension);
    }

    /// <summary>
    /// True when the cache file exists. Its time is then set to now, so that trims delete the files least recently used
    /// and seldom one being sent.
    /// </summary>
    public bool TryTouch(string path)
    {
        try
        {
            File.SetLastWriteTimeUtc(path, timeProvider.GetUtcNow().UtcDateTime);
            return true;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // Not made yet, or trimmed meanwhile: the caller makes it again.
            return false;
        }
    }

    /// <summary>Deletes the oldest files until the folder holds at most <paramref name="maximumBytes"/>. Returns the files deleted.</summary>
    public static int Trim(DirectoryInfo directory, long maximumBytes)
    {
        if (!directory.Exists)
        {
            return 0;
        }

        var files = directory.GetFiles().OrderBy(file => file.LastWriteTimeUtc).ToList();
        var total = files.Sum(file => file.Length);
        var deleted = 0;
        foreach (var file in files.TakeWhile(_ => total > maximumBytes))
        {
            var length = file.Length;
            try
            {
                file.Delete();
                total -= length;
                deleted++;
            }
            catch (IOException)
            {
                // A file being sent cannot be deleted on Windows. It stays until the next trim, and the cache is only over
                // its size until then.
            }
        }

        return deleted;
    }
}
