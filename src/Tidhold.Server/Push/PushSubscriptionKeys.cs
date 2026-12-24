using System.Buffers.Text;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;

namespace Tidhold.Server.Push;

/// <summary>
/// The two keys a browser gives with a push subscription (RFC 8291): its P-256 public key as an uncompressed point, and the
/// 16-byte authentication secret. Only keys the encryption can use are accepted.
/// </summary>
internal sealed record PushSubscriptionKeys
{
    /// <summary>Length of an uncompressed P-256 point: the 0x04 prefix, then X and Y of 32 bytes each.</summary>
    public const int PublicKeyLength = 65;

    /// <summary>Length of the authentication secret.</summary>
    public const int AuthenticationLength = 16;

    private PushSubscriptionKeys(byte[] publicKey, byte[] authentication)
    {
        PublicKey = publicKey;
        Authentication = authentication;
    }

    public byte[] PublicKey { get; }

    public byte[] Authentication { get; }

    public static PushSubscriptionKeys? Parse(string publicKey, string authentication)
    {
        if (!Base64Url.IsValid(publicKey) || !Base64Url.IsValid(authentication))
        {
            return null;
        }

        var point = Base64Url.DecodeFromChars(publicKey);
        var secret = Base64Url.DecodeFromChars(authentication);
        if (point.Length != PublicKeyLength || point[0] != 0x04 || secret.Length != AuthenticationLength || !IsOnCurve(point))
        {
            return null;
        }

        return new PushSubscriptionKeys(point, secret);
    }

    /// <summary>The receiver's key as .NET reads it.</summary>
    public ECDiffieHellman ToKey() => ECDiffieHellman.Create(new ECParameters
    {
        Curve = ECCurve.NamedCurves.nistP256,
        Q = new ECPoint { X = PublicKey[1..33], Y = PublicKey[33..] },
    });

    // A point off the curve would make every send fail, and some platforms only notice at the key agreement. The equation
    // of P-256, y² = x³ - 3x + b modulo p, is checked when the browser hands the key over.
    private static readonly BigInteger Prime = BigInteger.Parse("115792089210356248762697446949407573530086143415290314195533631308867097853951", CultureInfo.InvariantCulture);
    private static readonly BigInteger CurveB = BigInteger.Parse("41058363725152142129326129780047268409114441015993725554835256314039467401291", CultureInfo.InvariantCulture);

    private static bool IsOnCurve(byte[] point)
    {
        var x = new BigInteger(point.AsSpan(1, 32), isUnsigned: true, isBigEndian: true);
        var y = new BigInteger(point.AsSpan(33, 32), isUnsigned: true, isBigEndian: true);
        if (x >= Prime || y >= Prime)
        {
            return false;
        }

        var left = BigInteger.ModPow(y, 2, Prime);
        var right = ((BigInteger.ModPow(x, 3, Prime) - (3 * x) + CurveB) % Prime + Prime) % Prime;
        return left == right;
    }
}
