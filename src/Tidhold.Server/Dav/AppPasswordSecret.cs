using System.Security.Cryptography;
using System.Text;

namespace Tidhold.Server.Dav;

/// <summary>
/// Creates app passwords and their hashes. 160 random bits cannot be guessed from a SHA-256 hash, so the slow hash of
/// account passwords, which every WebDAV request would pay, buys nothing here (ADR 0027).
/// </summary>
internal static class AppPasswordSecret
{
    public const int HashLength = 32;

    // Base32 without the letters and digits that read alike: what the user may have to type on a phone.
    private const string Alphabet = "abcdefghijklmnopqrstuvwxyz234567";
    private const int RandomBytes = 20;
    private const int GroupLength = 4;
    private const int BitsPerCharacter = 5;
    private const int BitsPerByte = 8;
    private const int CharacterMask = 31;

    /// <summary>A new password: 32 characters in groups of four, such as <c>abcd-efgh-...</c>.</summary>
    public static string Create()
    {
        var bytes = RandomNumberGenerator.GetBytes(RandomBytes);
        var characters = new StringBuilder();
        var buffer = 0;
        var bits = 0;
        foreach (var value in bytes)
        {
            buffer = (buffer << BitsPerByte) | value;
            bits += BitsPerByte;
            while (bits >= BitsPerCharacter)
            {
                bits -= BitsPerCharacter;
                if (characters.Length > 0 && characters.Length % (GroupLength + 1) == GroupLength)
                {
                    characters.Append('-');
                }

                characters.Append(Alphabet[(buffer >> bits) & CharacterMask]);
            }
        }

        return characters.ToString();
    }

    /// <summary>Hash of the password as typed, its dashes, spaces and capitals left out.</summary>
    public static byte[] Hash(string password)
    {
        var normal = new string([.. password.Where(character => character is not ('-' or ' ')).Select(char.ToLowerInvariant)]);
        return SHA256.HashData(Encoding.UTF8.GetBytes(normal));
    }
}
