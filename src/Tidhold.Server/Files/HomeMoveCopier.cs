using System.Buffers;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Files;

/// <summary>
/// Copies a home to a staging folder on another disk and checks each file (ADR 0013). After a full copy, the source is
/// listed again and what changed meanwhile is copied again, since a write that started before the home became read-only
/// may still finish. The copy gives up after <see cref="HomeMovesOptions.MaximumPasses"/> passes.
/// </summary>
internal sealed class HomeMoveCopier(IOptions<HomeMovesOptions> options) : IFolderCopier
{
    /// <summary>
    /// Suffix of the folder beside the staging folder where each file is written before it is checked: outside the copied
    /// tree, so no temporary name can meet a user's file, and a copy cut short never looks complete.
    /// </summary>
    public const string PartsSuffix = ".parts";

    /// <summary>Total size of the files of the home. Fails on a link or an entry the server cannot read.</summary>
    public static Task<long> MeasureAsync(string source, CancellationToken cancellationToken) =>
        Task.FromResult(HomeSnapshot.Read(source, cancellationToken).Files.Values.Sum(file => file.Length));

    /// <summary>Copies the home into <paramref name="staging"/>, reporting each block of bytes written.</summary>
    public async Task CopyAsync(string source, string staging, Action<long> progress, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(staging);
        var parts = Directory.CreateDirectory(staging + PartsSuffix).FullName;
        try
        {
            await CopyPassesAsync(source, staging, parts, progress, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Directory.Delete(parts, recursive: true);
        }
    }

    private async Task CopyPassesAsync(string source, string staging, string parts, Action<long> progress, CancellationToken cancellationToken)
    {
        var copied = new Dictionary<string, HomeFileState>(StringComparer.Ordinal);
        var pass = 0;
        while (true)
        {
            pass++;
            var snapshot = HomeSnapshot.Read(source, cancellationToken);
            var changed = snapshot.Files.Where(file => !copied.TryGetValue(file.Key, out var state) || state != file.Value).Select(file => file.Key).ToList();
            var removed = copied.Keys.Where(name => !snapshot.Files.ContainsKey(name)).ToList();
            if (pass > 1 && changed.Count == 0 && removed.Count == 0)
            {
                RemoveFoldersNotIn(staging, snapshot);
                return;
            }

            if (pass > options.Value.MaximumPasses)
            {
                throw new HomeMoveException($"The home kept changing during {options.Value.MaximumPasses} copies (for example {changed.Concat(removed).First()}). Try again when it is not in use.");
            }

            foreach (var folder in snapshot.Folders)
            {
                Directory.CreateDirectory(PathIn(staging, folder));
            }

            foreach (var name in removed)
            {
                File.Delete(PathIn(staging, name));
                copied.Remove(name);
            }

            foreach (var name in changed)
            {
                // Files are copied one after the other, so one temporary name is enough.
                var file = new FileCopy(source, name, PathIn(staging, name), Path.Combine(parts, "file"));
                if (await CopyFileAsync(file, progress, cancellationToken).ConfigureAwait(false))
                {
                    copied[name] = snapshot.Files[name];
                }
            }
        }
    }

    private static string PathIn(string root, string name) => Path.Combine([root, .. name.Split('/')]);

    // Folders removed from the source after the first pass would otherwise stay in the copy.
    private static void RemoveFoldersNotIn(string staging, HomeSnapshot snapshot)
    {
        var kept = snapshot.Folders.ToHashSet(StringComparer.Ordinal);
        var extra = Directory.EnumerateDirectories(staging, "*", SearchOption.AllDirectories)
            .Select(path => (Path: path, Name: Path.GetRelativePath(staging, path).Replace(Path.DirectorySeparatorChar, '/')))
            .Where(entry => !kept.Contains(entry.Name))
            .OrderByDescending(entry => entry.Path.Length);
        foreach (var (path, _) in extra)
        {
            Directory.Delete(path, recursive: true);
        }
    }

    /// <summary>Copies one file under a temporary name, checks it against the source, then gives it its name.</summary>
    /// <returns>False when the source file was removed before it could be read.</returns>
    private async Task<bool> CopyFileAsync(FileCopy file, Action<long> progress, CancellationToken cancellationToken)
    {
        var (source, name, to, part) = file;
        var from = PathIn(source, name);
        var bufferSize = options.Value.CopyBufferBytes;
        var buffer = ArrayPool<byte>.Shared.Rent(bufferSize);
        try
        {
            using var sourceHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var written = File.GetLastWriteTimeUtc(from);
            var input = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using (input.ConfigureAwait(false))
            {
                // Checked once the file is open: an entry swapped for a link after the listing would make the copy read a
                // file outside the home and give it to this user.
                if (FileAccessPolicy.HasLinkBelow(source, from))
                {
                    throw new HomeMoveException($"{name} became a link during the move. Tidhold never creates one. Remove it on the server, then try again.");
                }

                var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize, FileOptions.Asynchronous);
                await using (output.ConfigureAwait(false))
                {
                    // Only the length seen at opening is copied: a file still growing would otherwise never end. The next pass
                    // sees the new length and copies the file again.
                    var remaining = input.Length;
                    int read;
                    while (remaining > 0 && (read = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(bufferSize, remaining)), cancellationToken).ConfigureAwait(false)) > 0)
                    {
                        remaining -= read;
                        sourceHash.AppendData(buffer, 0, read);
                        await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                        progress(read);
                    }

                    // The original is removed once the copy is checked: the copy must be on the disk by then, not only in memory.
                    await Task.Run(() => output.Flush(flushToDisk: true), cancellationToken).ConfigureAwait(false);
                }
            }

            var copyHash = await HashAsync(part, bufferSize, cancellationToken).ConfigureAwait(false);
            if (!sourceHash.GetHashAndReset().AsSpan().SequenceEqual(copyHash))
            {
                throw new HomeMoveException($"The copy of {name} does not match the original: the target disk may be failing.");
            }

            File.Move(part, to, overwrite: true);
            File.SetLastWriteTimeUtc(to, written);
            return true;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // Removed by a write that was already running. The next pass lists the source again and drops it from the copy.
            File.Delete(part);
            return false;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static async Task<byte[]> HashAsync(string path, int bufferSize, CancellationToken cancellationToken)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using (stream.ConfigureAwait(false))
        {
            return await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary>One file to copy: the home, its path in it, where it goes and the temporary file it is written to first.</summary>
internal sealed record FileCopy(string Source, string Name, string Target, string Part);

/// <summary>Size and time of a file of a home, to find what changed between two passes.</summary>
internal readonly record struct HomeFileState(long Length, DateTime LastWriteUtc);

/// <summary>The folders and files of a home, by path relative to it with <c>/</c> as separator.</summary>
internal sealed record HomeSnapshot(IReadOnlyList<string> Folders, IReadOnlyDictionary<string, HomeFileState> Files)
{
    public static HomeSnapshot Read(string root, CancellationToken cancellationToken)
    {
        var folders = new List<string>();
        var files = new Dictionary<string, HomeFileState>(StringComparer.Ordinal);
        var home = new DirectoryInfo(root);
        if (home.LinkTarget is not null || home.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            throw new HomeMoveException("The folder of the home is a link. Tidhold never creates one. Remove it on the server, then try again.");
        }

        var pending = new Stack<DirectoryInfo>([home]);
        while (pending.TryPop(out var folder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var entry in Entries(root, folder))
            {
                var name = Path.GetRelativePath(root, entry.FullName).Replace(Path.DirectorySeparatorChar, '/');
                if (entry.LinkTarget is not null || entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    throw new HomeMoveException($"{name} is a link. Tidhold never creates one. Remove it on the server, then try again.");
                }

                if (entry is DirectoryInfo child)
                {
                    folders.Add(name);
                    pending.Push(child);
                }
                else if (entry is FileInfo file)
                {
                    files[name] = new HomeFileState(file.Length, file.LastWriteTimeUtc);
                }
            }
        }

        // Parents before children, so folders can be created in order.
        folders.Sort(StringComparer.Ordinal);
        return new HomeSnapshot(folders, files);
    }

    private static FileSystemInfo[] Entries(string root, DirectoryInfo folder)
    {
        try
        {
            return folder.GetFileSystemInfos();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new HomeMoveException($"The server cannot read {Path.GetRelativePath(root, folder.FullName)}: {exception.Message}", exception);
        }
    }
}
