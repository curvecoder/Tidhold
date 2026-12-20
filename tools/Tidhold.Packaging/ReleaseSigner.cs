using System.Security.Cryptography;

namespace Tidhold.Packaging;

/// <summary>Creates the maintainer's release signing key and signs SHA256SUMS.txt with it (ADR 0017).</summary>
public static class ReleaseSigner
{
    /// <summary>Writes a new key pair: the private key stays with the maintainer, the public key ships with Tidhold.</summary>
    /// <exception cref="IOException">A private key is already there; it is never replaced, since every installation trusts it.</exception>
    public static async Task CreateKeysAsync(string privateKeyFile, string publicKeyFile, CancellationToken cancellationToken)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(privateKeyFile)) ?? ".");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        var writer = new StreamWriter(privateKeyFile, options);
        await using (writer.ConfigureAwait(false))
        {
            await writer.WriteAsync(key.ExportPkcs8PrivateKeyPem().AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        await File.WriteAllTextAsync(publicKeyFile, key.ExportSubjectPublicKeyInfoPem() + "\n", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes <c>SHA256SUMS.txt.sig</c> beside the checksum file, then checks it with the public key that ships with
    /// Tidhold, so that a release no installation could check never leaves the maintainer's machine.
    /// </summary>
    /// <exception cref="FileNotFoundException">The private key file does not exist.</exception>
    /// <exception cref="InvalidOperationException">The public key is not the pair of the private key.</exception>
    public static async Task SignAsync(string sumsFile, string privateKeyFile, string publicKeyFile, CancellationToken cancellationToken)
    {
        if (!File.Exists(privateKeyFile))
        {
            throw new FileNotFoundException($"The release signing key {privateKeyFile} was not found: create it with the keys command, or give its path.", privateKeyFile);
        }

        using var key = ECDsa.Create();
        key.ImportFromPem(await File.ReadAllTextAsync(privateKeyFile, cancellationToken).ConfigureAwait(false));
        var signature = key.SignData(await File.ReadAllBytesAsync(sumsFile, cancellationToken).ConfigureAwait(false), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        using var shipped = ECDsa.Create();
        shipped.ImportFromPem(await File.ReadAllTextAsync(publicKeyFile, cancellationToken).ConfigureAwait(false));
        if (!shipped.VerifyData(await File.ReadAllBytesAsync(sumsFile, cancellationToken).ConfigureAwait(false), signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence))
        {
            throw new InvalidOperationException($"The signing key {privateKeyFile} is not the pair of {publicKeyFile}: installations would refuse this release.");
        }

        await File.WriteAllTextAsync(sumsFile + ".sig", Convert.ToBase64String(signature) + "\n", cancellationToken).ConfigureAwait(false);
    }
}
