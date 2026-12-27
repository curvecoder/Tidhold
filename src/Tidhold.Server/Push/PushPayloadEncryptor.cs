using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Tidhold.Server.Push;

/// <summary>
/// Writes the body of a push message with the <c>aes128gcm</c> content encoding of RFC 8188, keyed as RFC 8291 says: only
/// the browser that subscribed can read it, not the push service that carries it.
/// </summary>
internal static class PushPayloadEncryptor
{
    /// <summary>Record size written in the header. A push message is one record, far shorter than this.</summary>
    public const int RecordSize = 4096;

    /// <summary>Longest body push services must accept (RFC 8291, section 4), header included.</summary>
    public const int MaximumBodyLength = 4096;

    private const int SaltLength = 16;
    private const int TagLength = 16;

    // Salt, record size, length of the key id, then the sender's 65-byte uncompressed point.
    private const int HeaderLength = SaltLength + sizeof(uint) + 1 + 65;
    private const byte LastRecordDelimiter = 0x02;

    private static readonly byte[] KeyInfoPrefix = "WebPush: info\0"u8.ToArray();
    private static readonly byte[] ContentKeyInfo = "Content-Encoding: aes128gcm\0"u8.ToArray();
    private static readonly byte[] NonceInfo = "Content-Encoding: nonce\0"u8.ToArray();

    /// <summary>The largest plaintext whose message push services must accept: 3993 bytes, as RFC 8291 says.</summary>
    public static int MaximumPlaintextLength => MaximumBodyLength - HeaderLength - TagLength - 1;

    /// <summary>Encrypts with a new sender key and a new salt, as every message must be.</summary>
    public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, PushSubscriptionKeys keys)
    {
        using var sender = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        return Encrypt(plaintext, keys, sender, RandomNumberGenerator.GetBytes(SaltLength), RecordSize);
    }

    /// <summary>Encrypts with the given sender key and salt, so that the example of RFC 8291 can be checked.</summary>
    internal static byte[] Encrypt(ReadOnlySpan<byte> plaintext, PushSubscriptionKeys keys, ECDiffieHellman sender, ReadOnlySpan<byte> salt, int recordSize)
    {
        if (plaintext.Length > recordSize - TagLength - 1)
        {
            throw new ArgumentOutOfRangeException(nameof(plaintext), plaintext.Length, "A push message is one record. This text does not fit in it.");
        }

        var senderParameters = sender.ExportParameters(includePrivateParameters: false);
        byte[] senderPublic = [0x04, .. senderParameters.Q.X ?? [], .. senderParameters.Q.Y ?? []];
        using var receiver = keys.ToKey();
        var secret = sender.DeriveRawSecretAgreement(receiver.PublicKey);
        byte[] keyInfo = [.. KeyInfoPrefix, .. keys.PublicKey, .. senderPublic];
        var inputKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 32, keys.Authentication, keyInfo);
        var contentKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, inputKey, 16, salt.ToArray(), ContentKeyInfo);
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, inputKey, 12, salt.ToArray(), NonceInfo);

        var headerLength = SaltLength + 4 + 1 + senderPublic.Length;
        var body = new byte[headerLength + plaintext.Length + 1 + TagLength];
        salt.CopyTo(body);
        BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(SaltLength, 4), (uint)recordSize);
        body[SaltLength + 4] = (byte)senderPublic.Length;
        senderPublic.CopyTo(body.AsSpan(SaltLength + 5));

        var padded = new byte[plaintext.Length + 1];
        plaintext.CopyTo(padded);
        padded[^1] = LastRecordDelimiter;
        using (var gcm = new AesGcm(contentKey, TagLength))
        {
            gcm.Encrypt(nonce, padded, body.AsSpan(headerLength, padded.Length), body.AsSpan(headerLength + padded.Length, TagLength));
        }

        // Only the encrypted body leaves. What could read it does not wait in memory for the garbage collector.
        foreach (var sensitive in new[] { secret, inputKey, contentKey, nonce, padded })
        {
            CryptographicOperations.ZeroMemory(sensitive);
        }

        return body;
    }
}
