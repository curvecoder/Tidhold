using System.Buffers.Binary;
using System.Formats.Cbor;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Tidhold.Server.Tests;

/// <summary>
/// A passkey authenticator in software, as a phone or Windows Hello would answer the browser: one P-256 key, "none"
/// attestation, user present and verified. It lets the tests run the whole passkey flow against the server.
/// </summary>
internal sealed class SoftwareAuthenticator : IDisposable
{
    private const string Origin = "https://localhost";

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly byte[] _credentialId = RandomNumberGenerator.GetBytes(16);
    private byte[] _userHandle = [];
    private uint _signCount;

    /// <summary>Whether it asks for a PIN, a face or a fingerprint. A bare security key only checks that someone touches it.</summary>
    public bool VerifiesUser { get; set; } = true;

    public string CredentialId => Base64Url(_credentialId);

    /// <summary>Answers <c>navigator.credentials.create()</c> for the options the server returned, as JSON.</summary>
    public string CreateCredential(JsonElement options)
    {
        var rpId = options.GetProperty("rp").GetProperty("id").GetString() ?? string.Empty;
        _userHandle = Convert.FromBase64String(ToBase64(options.GetProperty("user").GetProperty("id").GetString() ?? string.Empty));
        var clientData = ClientData("webauthn.create", options.GetProperty("challenge").GetString());
        var authenticatorData = AuthenticatorData(rpId, flags: 0x45, AttestedCredentialData());

        var attestation = new CborWriter();
        attestation.WriteStartMap(3);
        attestation.WriteTextString("fmt");
        attestation.WriteTextString("none");
        attestation.WriteTextString("attStmt");
        attestation.WriteStartMap(0);
        attestation.WriteEndMap();
        attestation.WriteTextString("authData");
        attestation.WriteByteString(authenticatorData);
        attestation.WriteEndMap();

        return Credential(new JsonObject
        {
            ["clientDataJSON"] = Base64Url(clientData),
            ["attestationObject"] = Base64Url(attestation.Encode()),
            ["transports"] = new JsonArray("internal"),
        });
    }

    /// <summary>Answers <c>navigator.credentials.get()</c> for the options the server returned, as JSON.</summary>
    public string GetAssertion(JsonElement options)
    {
        var rpId = options.GetProperty("rpId").GetString() ?? string.Empty;
        var clientData = ClientData("webauthn.get", options.GetProperty("challenge").GetString());
        _signCount++;
        var authenticatorData = AuthenticatorData(rpId, flags: (byte)(VerifiesUser ? 0x05 : 0x01), attestedCredentialData: []);
        var signature = _key.SignData([.. authenticatorData, .. SHA256.HashData(clientData)], HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

        return Credential(new JsonObject
        {
            ["clientDataJSON"] = Base64Url(clientData),
            ["authenticatorData"] = Base64Url(authenticatorData),
            ["signature"] = Base64Url(signature),
            ["userHandle"] = Base64Url(_userHandle),
        });
    }

    public void Dispose() => _key.Dispose();

    private static byte[] ClientData(string type, string? challenge) =>
        Encoding.UTF8.GetBytes(new JsonObject { ["type"] = type, ["challenge"] = challenge, ["origin"] = Origin, ["crossOrigin"] = false }.ToJsonString());

    private byte[] AuthenticatorData(string rpId, byte flags, byte[] attestedCredentialData)
    {
        var counter = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(counter, _signCount);
        return [.. SHA256.HashData(Encoding.UTF8.GetBytes(rpId)), flags, .. counter, .. attestedCredentialData];
    }

    private byte[] AttestedCredentialData()
    {
        var parameters = _key.ExportParameters(includePrivateParameters: false);
        var publicKey = new CborWriter();
        publicKey.WriteStartMap(5);
        publicKey.WriteInt32(1);
        publicKey.WriteInt32(2);
        publicKey.WriteInt32(3);
        publicKey.WriteInt32(-7);
        publicKey.WriteInt32(-1);
        publicKey.WriteInt32(1);
        publicKey.WriteInt32(-2);
        publicKey.WriteByteString(parameters.Q.X ?? []);
        publicKey.WriteInt32(-3);
        publicKey.WriteByteString(parameters.Q.Y ?? []);
        publicKey.WriteEndMap();

        var length = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(length, (ushort)_credentialId.Length);
        return [.. new byte[16], .. length, .. _credentialId, .. publicKey.Encode()];
    }

    private string Credential(JsonObject response) => new JsonObject
    {
        ["id"] = CredentialId,
        ["rawId"] = CredentialId,
        ["type"] = "public-key",
        ["authenticatorAttachment"] = "platform",
        ["response"] = response,
        ["clientExtensionResults"] = new JsonObject(),
    }.ToJsonString();

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string ToBase64(string base64Url)
    {
        var base64 = base64Url.Replace('-', '+').Replace('_', '/');
        return base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
    }
}
