using System.Security.Cryptography;

namespace Tidhold.Ctl;

/// <summary>
/// Checks that the maintainer's key signed SHA256SUMS.txt, so that an archive replaced together with its checksum is
/// refused (ADR 0017). The checksum then ties the archive to the signed file.
/// </summary>
internal static class ReleaseSignature
{
    public const string SignatureFile = ReleaseChecksum.SumsFile + ".sig";

    private const string KeySetting = ReleasesOptions.SectionName + ":SigningKeyFile";

    /// <summary>Checks the signature beside <paramref name="archive"/> with the public key in <paramref name="keyFile"/>.</summary>
    /// <returns>The reason the release cannot be trusted, or null when its checksums are signed by the key.</returns>
    public static async Task<string?> FindProblemAsync(string archive, string keyFile, CancellationToken cancellationToken)
    {
        if (!File.Exists(keyFile))
        {
            return $"The trusted release key {keyFile} does not exist: install it, or set {KeySetting}.";
        }

        using var key = ECDsa.Create();
        if (await ReadPublicKeyAsync(keyFile, key, cancellationToken).ConfigureAwait(false) is { } unusable)
        {
            return unusable;
        }

        var folder = Path.GetDirectoryName(Path.GetFullPath(archive)) ?? ".";
        var signaturePath = Path.Combine(folder, SignatureFile);
        var sumsPath = Path.Combine(folder, ReleaseChecksum.SumsFile);
        if (!File.Exists(signaturePath) || !File.Exists(sumsPath))
        {
            return $"{SignatureFile} was not found next to the archive: download it with the archive.";
        }

        byte[] signature;
        try
        {
            signature = Convert.FromBase64String((await File.ReadAllTextAsync(signaturePath, cancellationToken).ConfigureAwait(false)).Trim());
        }
        catch (FormatException)
        {
            return $"{SignatureFile} is not a signature: download it again.";
        }

        var sums = await File.ReadAllBytesAsync(sumsPath, cancellationToken).ConfigureAwait(false);
        // DER, the form openssl reads: get-tidhold.sh checks the same file before it runs anything from the archive.
        return key.VerifyData(sums, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)
            ? null
            : $"{ReleaseChecksum.SumsFile} is not signed by the trusted release key: this archive may have been altered.";
    }

    // Only a single PUBLIC KEY block on the P-256 curve is accepted: a private key copied there by mistake must be
    // noticed, and a key of another kind would otherwise fail with an exception instead of a message.
    private static async Task<string?> ReadPublicKeyAsync(string keyFile, ECDsa key, CancellationToken cancellationToken)
    {
        var text = await File.ReadAllTextAsync(keyFile, cancellationToken).ConfigureAwait(false);
        if (!PemEncoding.TryFind(text, out var fields) || !text[fields.Label].Equals("PUBLIC KEY", StringComparison.Ordinal))
        {
            return $"{keyFile} holds no public key in PEM form: check {KeySetting}.";
        }

        try
        {
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(text[fields.Base64Data]), out _);
        }
        catch (CryptographicException)
        {
            return $"{keyFile} is not an ECDSA P-256 public key: check {KeySetting}.";
        }

        var curve = key.ExportParameters(includePrivateParameters: false).Curve;
        return curve.IsNamed && string.Equals(curve.Oid.Value, ECCurve.NamedCurves.nistP256.Oid.Value, StringComparison.Ordinal)
            ? null
            : $"{keyFile} is not an ECDSA P-256 public key: check {KeySetting}.";
    }
}
