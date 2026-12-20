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

    public static string WriteWithManifest(string folder, string fileName, string manifest, params (string Name, string Content)[] extraEntries)
    {
        Directory.CreateDirectory(folder);
        var archive = Path.Combine(folder, fileName);
        using (var file = File.Create(archive))
        using (var gzip = new GZipStream(file, CompressionLevel.Fastest))
        using (var tar = new TarWriter(gzip, TarEntryFormat.Pax))
        {
            foreach (var (name, content) in extraEntries.Prepend(("release.json", manifest)).Append(("server/marker.txt", fileName)))
            {
                var entry = new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(Encoding.UTF8.GetBytes(content)) };
                tar.WriteEntry(entry);
            }
        }

        var sums = Path.Combine(folder, "SHA256SUMS.txt");
        var hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(archive)));
        File.AppendAllText(sums, $"{hash}  {fileName}\n");
        TestReleaseKey.Sign(sums);
        return archive;
    }
}
