using System.Globalization;
using System.Text.RegularExpressions;

namespace Tidhold.Server.Passwords;

/// <summary>
/// Memory and passes of an Argon2id hash, read from the hash itself: the PHC string format carries them, so a hash made
/// before a settings change still verifies, and tells whether it is weaker than the current settings.
/// </summary>
internal sealed partial record PasswordHashCost(int MemoryKibibytes, int Iterations)
{
    /// <summary>Conversion of the memory setting, in megabytes, to the kibibytes of the hash format.</summary>
    public const int KibibytesPerMegabyte = 1024;

    /// <summary>Conversion of kibibytes to the bytes the Argon2id library takes.</summary>
    public const int BytesPerKibibyte = 1024;

    /// <summary>Most memory a hash may ask for, in megabytes: the Argon2id library takes the memory in bytes as a 32-bit number.</summary>
    public const int MaximumMemoryMegabytes = 1024;

    /// <summary>Most passes a hash may ask for. A stored hash above it is refused instead of computed, and so is a setting above it.</summary>
    public const int MaximumIterations = 16;

    /// <summary>Start of every Argon2id hash Tidhold writes: the variant and version 0x13 of the algorithm (RFC 9106).</summary>
    public const string Prefix = "$argon2id$v=19$";

    /// <summary>The cost new hashes are made with under <paramref name="settings"/>.</summary>
    public static PasswordHashCost Of(PasswordStorageOptions settings) => new(settings.HashMemoryMegabytes * KibibytesPerMegabyte, settings.HashIterations);

    /// <summary>Memory in bytes, the unit the Argon2id library takes.</summary>
    public int MemoryBytes => MemoryKibibytes * BytesPerKibibyte;

    /// <summary>Whether a hash of this cost is cheaper to attack than one of <paramref name="current"/> in memory or passes.</summary>
    public bool IsBelow(PasswordHashCost current) => MemoryKibibytes < current.MemoryKibibytes || Iterations < current.Iterations;

    /// <summary>Whether a hash of this cost asks for more memory or passes than <see cref="MaximumMemoryMegabytes"/> and <see cref="MaximumIterations"/> allow.</summary>
    public bool ExceedsCeiling => MemoryKibibytes > MaximumMemoryMegabytes * KibibytesPerMegabyte || Iterations > MaximumIterations;

    /// <summary>The cost written in an Argon2id hash, or null when the text is not one.</summary>
    public static PasswordHashCost? ReadFrom(string encoded)
    {
        var match = ParametersPattern().Match(encoded);
        if (!match.Success
            || !int.TryParse(match.Groups["memory"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var memory)
            || !int.TryParse(match.Groups["iterations"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var iterations))
        {
            return null;
        }

        return new PasswordHashCost(memory, iterations);
    }

    [GeneratedRegex(@"^\$argon2id\$v=19\$m=(?<memory>[0-9]{1,9}),t=(?<iterations>[0-9]{1,9}),p=[0-9]{1,3}\$[A-Za-z0-9+/]+\$[A-Za-z0-9+/]+$", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ParametersPattern();
}
