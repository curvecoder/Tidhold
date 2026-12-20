using System.Security.Cryptography;

namespace Tidhold.Ctl.Tests;

/// <summary>The release signing key of the tests, standing for the maintainer's key (ADR 0017).</summary>
internal static class TestReleaseKey
{
    private static readonly ECDsa Key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public static string PrivatePem => Key.ExportPkcs8PrivateKeyPem();

    public static string PublicPem => Key.ExportSubjectPublicKeyInfoPem();

    /// <summary>Signs the checksum file the way the packaging tool does.</summary>
    public static void Sign(string sums) =>
        File.WriteAllText(sums + ".sig", Convert.ToBase64String(Key.SignData(File.ReadAllBytes(sums), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)) + "\n");
}
