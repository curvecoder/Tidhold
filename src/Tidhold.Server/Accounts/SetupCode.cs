using System.Security.Cryptography;
using System.Text;

namespace Tidhold.Server.Accounts;

/// <summary>
/// One-time code required to create the first administrator. It exists only while no account exists, and only the person who
/// can read the server's log or data folder knows it, so a fresh instance exposed on the Internet cannot be claimed by someone else.
/// </summary>
internal sealed class SetupCode
{
    // RFC 4648 base32: no lowercase letters, no 0, 1 or 8, so the code survives being read aloud or copied by hand.
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const int RandomBytes = 15;
    private const int GroupLength = 4;

    private readonly Lock _gate = new();
    private byte[]? _expected;

    /// <summary>Serializes the creation of the first administrator, so two requests cannot both create one.</summary>
    public SemaphoreSlim CreationGate { get; } = new(1, 1);

    public bool IsActive
    {
        get
        {
            lock (_gate)
            {
                return _expected is not null;
            }
        }
    }

    /// <summary>Creates a new code and returns it grouped for display, such as <c>ABCD-EFGH-…</c>.</summary>
    public string Generate()
    {
        var characters = Encode(RandomNumberGenerator.GetBytes(RandomBytes));
        lock (_gate)
        {
            _expected = Encoding.ASCII.GetBytes(characters);
        }

        return string.Join('-', characters.Chunk(GroupLength).Select(group => new string(group)));
    }

    /// <summary>Compares in constant time, ignoring case, spaces and dashes.</summary>
    public bool Matches(string typed)
    {
        var normalized = Encoding.ASCII.GetBytes(new string(typed.Where(character => character is not ('-' or ' ')).Select(char.ToUpperInvariant).ToArray()));
        lock (_gate)
        {
            return _expected is not null && CryptographicOperations.FixedTimeEquals(normalized, _expected);
        }
    }

    public void Deactivate()
    {
        lock (_gate)
        {
            _expected = null;
        }
    }

    private static string Encode(byte[] bytes)
    {
        var builder = new StringBuilder(bytes.Length * 8 / 5);
        var buffer = 0;
        var bits = 0;
        foreach (var value in bytes)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                builder.Append(Alphabet[(buffer >> bits) & 0x1F]);
            }
        }

        return builder.ToString();
    }
}
