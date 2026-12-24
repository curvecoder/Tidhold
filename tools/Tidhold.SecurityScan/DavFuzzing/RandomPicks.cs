using System.Globalization;

namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>
/// Draws from the seeded generator only, never from a clock or a global source, so that a seed always gives the same requests.
/// </summary>
internal static class RandomPicks
{
    public static T Pick<T>(this Random random, IReadOnlyList<T> items) => items[random.Next(items.Count)];

    /// <summary>True <paramref name="percent"/> times out of a hundred.</summary>
    public static bool Chance(this Random random, int percent) => random.Next(100) < percent;

    /// <summary>A GUID drawn from the seed, written without dashes as the server writes collection names.</summary>
    public static string GuidText(this Random random)
    {
        Span<byte> bytes = stackalloc byte[16];
        random.NextBytes(bytes);
        return new Guid(bytes).ToString("N", CultureInfo.InvariantCulture);
    }

    /// <summary>Lowercase letters and digits, safe in a path segment, a header and an XML text node.</summary>
    public static string Word(this Random random, int minimumLength, int maximumLength)
    {
        const string letters = "abcdefghijklmnopqrstuvwxyz0123456789";
        var length = random.Next(minimumLength, maximumLength + 1);
        return string.Create(length, random, (characters, source) =>
        {
            for (var index = 0; index < characters.Length; index++)
            {
                characters[index] = letters[source.Next(letters.Length)];
            }
        });
    }

    /// <summary>A name the fuzzer gives to what it creates, so that the check after the run can find it wherever it landed.</summary>
    public static string MarkedName(this Random random) => DavFuzzMarker.Prefix + random.Word(4, 8);

    public static byte[] Bytes(this Random random, int length)
    {
        var bytes = new byte[length];
        random.NextBytes(bytes);
        return bytes;
    }
}

/// <summary>The prefix of every name the fuzzer creates.</summary>
internal static class DavFuzzMarker
{
    public const string Prefix = "davfuzz-";
}
