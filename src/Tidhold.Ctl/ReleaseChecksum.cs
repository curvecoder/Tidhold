using System.Security.Cryptography;

namespace Tidhold.Ctl;

/// <summary>
/// Checks an archive against its line in SHA256SUMS.txt, beside it, before anything is extracted. It detects a damaged
/// download, not a forged release: both files come from the same place (ADR 0012).
/// </summary>
internal static class ReleaseChecksum
{
    public const string SumsFile = "SHA256SUMS.txt";

    /// <summary>Checks the archive against its line in SHA256SUMS.txt beside it.</summary>
    /// <returns>The reason the archive cannot be used, or null when it matches.</returns>
    public static async Task<string?> FindProblemAsync(string archive, CancellationToken cancellationToken)
    {
        if (!File.Exists(archive))
        {
            return $"The archive {archive} does not exist.";
        }

        var sums = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(archive)) ?? ".", SumsFile);
        if (!File.Exists(sums))
        {
            return $"{SumsFile} was not found next to the archive: download it with the archive.";
        }

        var name = Path.GetFileName(archive);
        var expected = (await File.ReadAllLinesAsync(sums, cancellationToken).ConfigureAwait(false))
            .Select(line => line.Split(' ', 2, StringSplitOptions.TrimEntries))
            .Where(parts => parts.Length == 2 && string.Equals(parts[1].TrimStart('*'), name, StringComparison.Ordinal))
            .Select(parts => parts[0])
            .FirstOrDefault();
        if (expected is null)
        {
            return $"{SumsFile} has no line for {name}.";
        }

        var stream = File.OpenRead(archive);
        await using (stream.ConfigureAwait(false))
        {
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
            return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase)
                ? null
                : $"{name} does not match its checksum in {SumsFile}: download it again.";
        }
    }
}
