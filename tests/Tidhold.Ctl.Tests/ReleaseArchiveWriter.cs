using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Tidhold.Ctl.Tests;

/// <summary>Writes release archives and their SHA256SUMS.txt the way the packaging script does.</summary>
internal static class ReleaseArchiveWriter
{
    public static string Write(string folder, string version, params (string Name, string Content)[] extraEntries) =>
        WriteWithManifest(folder, $"tidhold-{version}.tar.gz", $$"""{"version":"{{version}}"}""", extraEntries);

    public static string WriteWithManifest(string folder, string fileName, string manifest, params (string Name, string Content)[] extraEntries) =>
        WriteEntries(folder, fileName, [.. extraEntries.Prepend(("release.json", manifest)).Append(("server/marker.txt", fileName))
            .Select(entry => File(entry.Item1, Encoding.UTF8.GetBytes(entry.Item2)))]);

    /// <summary>Writes a manifest made of raw bytes, which need not be valid UTF-8.</summary>
    public static string WriteWithManifestBytes(string folder, string fileName, byte[] manifest) =>
        WriteEntries(folder, fileName, [File("release.json", manifest), File("server/marker.txt", Encoding.UTF8.GetBytes(fileName))]);

    /// <summary>Writes a valid release with one more file whose permissions are <paramref name="mode"/>.</summary>
    public static string WriteWithMode(string folder, string version, string name, UnixFileMode mode)
    {
        var entry = File(name, Encoding.UTF8.GetBytes(name));
        entry.Mode = mode;
        return WriteEntries(folder, $"tidhold-{version}.tar.gz", [File("release.json", Encoding.UTF8.GetBytes($$"""{"version":"{{version}}"}""")), entry]);
    }

    private static PaxTarEntry File(string name, byte[] content) =>
        new(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(content) };

    private static string WriteEntries(string folder, string fileName, IReadOnlyList<PaxTarEntry> entries)
    {
        Directory.CreateDirectory(folder);
        var archive = Path.Combine(folder, fileName);
        using (var file = System.IO.File.Create(archive))
        using (var gzip = new GZipStream(file, CompressionLevel.Fastest))
        using (var tar = new TarWriter(gzip, TarEntryFormat.Pax))
        {
            foreach (var entry in entries)
            {
                tar.WriteEntry(entry);
            }
        }

        var sums = Path.Combine(folder, "SHA256SUMS.txt");
        var hash = Convert.ToHexStringLower(SHA256.HashData(System.IO.File.ReadAllBytes(archive)));
        System.IO.File.AppendAllText(sums, $"{hash}  {fileName}\n");
        TestReleaseKey.Sign(sums);
        return archive;
    }
}
