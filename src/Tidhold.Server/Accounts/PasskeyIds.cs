namespace Tidhold.Server.Accounts;

/// <summary>Credential identifiers as they travel in URLs and in the browser's WebAuthn API: base64url without padding.</summary>
internal static class PasskeyIds
{
    public static string Format(byte[] credentialId) =>
        Convert.ToBase64String(credentialId).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[]? Parse(string text)
    {
        var base64 = text.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
        var buffer = new byte[base64.Length];
        return Convert.TryFromBase64String(base64, buffer, out var length) ? buffer[..length] : null;
    }
}
