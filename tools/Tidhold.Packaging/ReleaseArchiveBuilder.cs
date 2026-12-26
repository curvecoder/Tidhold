using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Tidhold.Packaging;

/// <summary>
/// Writes a release archive (ADR 0012) from a staging folder: its files at the root of the archive, with Unix modes,
/// since an archive written on Windows carries none, then records its checksum in SHA256SUMS.txt beside it.
/// </summary>
internal static class ReleaseArchiveBuilder
{
    public const string SumsFile = "SHA256SUMS.txt";

    private const UnixFileMode ExecutableMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    private const UnixFileMode RegularMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    public static async Task WriteAsync(string stagingFolder, string archive, IReadOnlyCollection<string> executables, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(archive)) ?? ".");
        var marked = executables.ToHashSet(StringComparer.Ordinal);
        var file = File.Create(archive);
        await using (file.ConfigureAwait(false))
        {
            var gzip = new GZipStream(file, CompressionLevel.Optimal);
            await using (gzip.ConfigureAwait(false))
            {
                var tar = new TarWriter(gzip, TarEntryFormat.Pax);
                await using (tar.ConfigureAwait(false))
                {
                    // Sorted, so that two runs on the same files give the same layout.
                    var files = Directory.EnumerateFiles(stagingFolder, "*", SearchOption.AllDirectories)
                        .Select(path => (Path: path, Name: Path.GetRelativePath(stagingFolder, path).Replace('\\', '/')))
                        .OrderBy(entry => entry.Name, StringComparer.Ordinal);
                    foreach (var (path, name) in files)
                    {
                        await AddAsync(tar, path, name, marked.Contains(name) ? ExecutableMode : RegularMode, cancellationToken).ConfigureAwait(false);
                    }
                }
            }
        }

        await RecordChecksumAsync(archive, cancellationToken).ConfigureAwait(false);
    }

    private static async Task AddAsync(TarWriter tar, string path, string name, UnixFileMode mode, CancellationToken cancellationToken)
    {
        var data = File.OpenRead(path);
        await using (data.ConfigureAwait(false))
        {
            var entry = new PaxTarEntry(TarEntryType.RegularFile, name) { Mode = mode, ModificationTime = new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero), DataStream = data };
            await tar.WriteEntryAsync(entry, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Writes the checksum of a file in SHA256SUMS.txt beside it, in place of the one it had.</summary>
    public static async Task RecordChecksumAsync(string archive, CancellationToken cancellationToken)
    {
        var name = Path.GetFileName(archive);
        var sums = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(archive)) ?? ".", SumsFile);
        var stream = File.OpenRead(archive);
        string hash;
        await using (stream.ConfigureAwait(false))
        {
            hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
        }

        var others = File.Exists(sums)
            ? (await File.ReadAllLinesAsync(sums, cancellationToken).ConfigureAwait(false)).Where(line => !line.EndsWith("  " + name, StringComparison.Ordinal))
            : [];
        // Line feeds only, whatever system builds the release: sha256sum -c on Linux reads a carriage return as part of
        // the file name. ReadAllLines above accepts both, so a file written by an older build is rewritten cleanly.
        var lines = others.Append(string.Create(CultureInfo.InvariantCulture, $"{hash}  {name}"));
        await File.WriteAllTextAsync(sums, string.Concat(lines.Select(line => line + "\n")), cancellationToken).ConfigureAwait(false);
    }
}
