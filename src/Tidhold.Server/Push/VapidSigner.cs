using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Tidhold.Server.Push;

/// <summary>
/// Signs a push request with the server's key (VAPID, RFC 8292): a JSON Web Token in ES256 for the push service's origin,
/// with the contact the service may use, followed by the public key that verifies it.
/// </summary>
internal static class VapidSigner
{
    // The header never changes: ES256, JSON Web Token.
    private static readonly string Header = Base64Url.EncodeToString("{\"typ\":\"JWT\",\"alg\":\"ES256\"}"u8);

    public static string Authorization(ECDsa key, Uri endpoint, string subject, DateTimeOffset expiry)
    {
        var claims = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["aud"] = endpoint.GetLeftPart(UriPartial.Authority),
            ["exp"] = expiry.ToUnixTimeSeconds(),
            ["sub"] = subject,
        });
        var unsigned = $"{Header}.{Base64Url.EncodeToString(claims)}";

        // ES256 wants the signature as R then S, 32 bytes each, which is what .NET writes by default (IEEE P1363).
        var signature = key.SignData(Encoding.ASCII.GetBytes(unsigned), HashAlgorithmName.SHA256);
        return $"vapid t={unsigned}.{Base64Url.EncodeToString(signature)}, k={PublicKeyOf(key)}";
    }

    /// <summary>The public key as the browser takes it in <c>applicationServerKey</c>: an uncompressed point in base64url.</summary>
    public static string PublicKeyOf(ECDsa key)
    {
        var point = key.ExportParameters(includePrivateParameters: false).Q;
        byte[] bytes = [0x04, .. point.X ?? [], .. point.Y ?? []];
        return Base64Url.EncodeToString(bytes);
    }
}
