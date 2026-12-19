using System.Buffers.Text;
using System.Security.Cryptography;

namespace Tidhold.Server.Accounts;

/// <summary>Random tokens of account links and the hash stored in their place.</summary>
internal static class AccountLinkToken
{
    // 256 bits: ADR 0006 requires at least 128, and the token travels only once, so its length costs nothing.
    private const int TokenBytes = 32;

    /// <summary>Longest text accepted as a token; the base64url form of 32 bytes is 43 characters.</summary>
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
