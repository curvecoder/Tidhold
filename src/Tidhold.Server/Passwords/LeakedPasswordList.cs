using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Tidhold.Server.Passwords;

/// <summary>
/// The most common leaked passwords, shipped with Tidhold so that no outside service is asked (ADR 0043). Each entry is kept
/// as a 64-bit fingerprint of its lower-case form in a sorted array: about 800 KB for the 100,000 entries, where the strings
/// themselves would take several megabytes. Two different passwords share a fingerprint with a chance of about one in 10^14,
/// which at worst refuses a password that was not in the list.
/// </summary>
internal sealed class LeakedPasswordList
{
    private const string ResourceName = "Tidhold.Server.Passwords.leaked-passwords.txt";

    // Read on the first password chosen, not at start: most starts of the server never need it.
    private readonly Lazy<ulong[]> _fingerprints = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Number of distinct entries, compared without case.</summary>
    public int Count => _fingerprints.Value.Length;

    /// <summary>
    /// Whether the password is in the list, without regard to case: a leaked password typed in capitals is tried by the same
    /// attacks.
    /// </summary>
    public bool Contains(string password) => password.Length > 0 && Array.BinarySearch(_fingerprints.Value, Fingerprint(password)) >= 0;

    private static ulong[] Load()
    {
        using var stream = typeof(LeakedPasswordList).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The list of leaked passwords {ResourceName} is missing from the server assembly.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var fingerprints = new List<ulong>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0)
            {
                fingerprints.Add(Fingerprint(line));
            }
        }

        fingerprints.Sort();
        return [.. fingerprints.Distinct()];
    }

    private static ulong Fingerprint(string password)
    {
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(password.ToLowerInvariant()), digest);
        return BinaryPrimitives.ReadUInt64LittleEndian(digest);
    }
}
