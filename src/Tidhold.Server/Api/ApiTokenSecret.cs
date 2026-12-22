using System.Security.Cryptography;
using System.Text;

namespace Tidhold.Server.Api;

/// <summary>
/// Creates API tokens and reads the ones clients send. A token is <c>tdh_</c>, a public id of 80 random bits that finds the
/// row, <c>_</c>, and a secret of 260 random bits. Only the SHA-256 of the whole token is stored: a secret that long cannot be
/// guessed from it, so the slow hash of passwords would only slow every request (ADR 0041).
/// </summary>
internal static class ApiTokenSecret
{
    public const int HashLength = 32;

    public const int PublicIdLength = 16;

    private const string Prefix = "tdh_";
    private const int SecretLength = 52;
    private const char Separator = '_';

    // Base32 in lower case: a token stays one word that terminals and YAML files leave alone.
    private const string Alphabet = "abcdefghijklmnopqrstuvwxyz234567";
    private const int BitsPerCharacter = 5;
    private const int BitsPerByte = 8;
    private const int PrefixLength = 4;

    /// <summary>Length of every token, which a received text must have before anything else is read.</summary>
    public const int Length = PrefixLength + PublicIdLength + 1 + SecretLength;

    /// <summary>A new token and its public id.</summary>
    public static (string Token, string PublicId) Create()
    {
        var publicId = RandomText(PublicIdLength);
        return ($"{Prefix}{publicId}{Separator}{RandomText(SecretLength)}", publicId);
    }

    /// <summary>The public id of a received token, or null when the text has not the form of a token.</summary>
    public static string? PublicIdOf(string token)
    {
        if (token.Length != Length
            || !token.StartsWith(Prefix, StringComparison.Ordinal)
            || token[Prefix.Length + PublicIdLength] != Separator
            || token.AsSpan(Prefix.Length, PublicIdLength).ContainsAnyExcept(Alphabet)
            || token.AsSpan(Prefix.Length + PublicIdLength + 1).ContainsAnyExcept(Alphabet))
        {
            return null;
        }

        return token.Substring(Prefix.Length, PublicIdLength);
    }

    public static byte[] Hash(string token) => SHA256.HashData(Encoding.ASCII.GetBytes(token));

    private static string RandomText(int length)
    {
        // Each character takes 5 of the random bits, so the text carries length × 5 bits of chance.
        var bytes = RandomNumberGenerator.GetBytes(((length * BitsPerCharacter) + BitsPerByte - 1) / BitsPerByte);
        var text = new StringBuilder(length);
        var buffer = 0;
        var bits = 0;
        foreach (var value in bytes)
        {
            buffer = (buffer << BitsPerByte) | value;
            bits += BitsPerByte;
            while (bits >= BitsPerCharacter && text.Length < length)
            {
                bits -= BitsPerCharacter;
                text.Append(Alphabet[(buffer >> bits) & (Alphabet.Length - 1)]);
            }
        }

        return text.ToString();
    }
}
