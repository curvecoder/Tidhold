using System.Buffers.Text;
using System.Security.Cryptography;

namespace Tidhold.Server.Security;

/// <summary>Random tokens of account links and public links, and the hash stored in their place.</summary>
internal static class RandomToken
{
    // 256 bits: ADRs 0005 and 0006 require at least 128, and a longer link costs nothing.
    private const int TokenBytes = 32;

    /// <summary>Longest text accepted as a token. The base64url form of 32 bytes is 43 characters.</summary>
    public const int MaximumLength = 64;

    public static (string Token, byte[] Hash) Create()
    {
        var bytes = RandomNumberGenerator.GetBytes(TokenBytes);
        return (Base64Url.EncodeToString(bytes), SHA256.HashData(bytes));
    }

    /// <summary>Hash of a token received from a client, or null when the text cannot be a token.</summary>
    public static byte[]? HashOf(string token)
    {
        if (token.Length > MaximumLength || !Base64Url.IsValid(token))
        {
            return null;
        }

        var bytes = Base64Url.DecodeFromChars(token);
        return bytes.Length == TokenBytes ? SHA256.HashData(bytes) : null;
    }
}
