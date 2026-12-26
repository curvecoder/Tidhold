using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Velopack;
using Velopack.Logging;
using Velopack.Sources;

namespace Tidhold.Sync.Desktop.Desk;

/// <summary>
/// Finds the updates among the files of a release, and refuses any that the release key did not sign (ADR 0060). The key
/// signs SHA256SUMS.txt, which gives the digest of the list of packages, which gives the digest of the package.
/// </summary>
/// <param name="client">Client of the requests. No password is sent with them.</param>
/// <param name="address">Folder of the files.</param>
/// <param name="publicKey">Public key of the releases, in PEM form.</param>
/// <param name="idleTime">Time without a byte after which a request is given up.</param>
internal sealed class SignedUpdateSource(HttpClient client, Uri address, string publicKey, TimeSpan idleTime) : IUpdateSource
{
    private const string SumsFile = "SHA256SUMS.txt";

    // The lists are a few hundred bytes long. A longer answer is something else.
    private const int MaximumListBytes = 1024 * 1024;

    private readonly Uri _folder = new(address.AbsoluteUri.TrimEnd('/') + '/');

    public async Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger logger, string? appId, string channel, Guid? stagingId = null, VelopackAsset? latestLocalRelease = null)
    {
        var sums = await ReadListAsync(SumsFile).ConfigureAwait(false);
        var name = $"releases.{channel}.json";
        if (!IsSigned(sums, await ReadListAsync(SumsFile + ".sig").ConfigureAwait(false)))
        {
            throw new InvalidDataException($"{SumsFile} is not signed by the release key: no update is taken from {_folder}.");
        }

        var expected = FindDigest(Encoding.UTF8.GetString(sums), name);
        if (expected is null)
        {
            // A release of the server alone.
            return new VelopackAssetFeed();
        }

        var list = await ReadListAsync(name).ConfigureAwait(false);
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(list)), expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"{name} is not the one that was signed.");
        }

        return VelopackAssetFeed.FromJson(Encoding.UTF8.GetString(list));
    }

    public async Task DownloadReleaseEntry(IVelopackLogger logger, VelopackAsset releaseEntry, string localFile, Action<int> progress, CancellationToken cancelToken = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancelToken);
        limit.CancelAfter(idleTime);
        using var response = await client.GetAsync(AddressOf(releaseEntry.FileName), HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var source = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(false);
        await using (source.ConfigureAwait(false))
        {
            var file = new FileStream(localFile, FileMode.Create, FileAccess.Write, FileShare.None);
            await using (file.ConfigureAwait(false))
            {
                var (buffer, written) = (new byte[81920], 0L);
                int read;
                while (written <= releaseEntry.Size && (read = await source.ReadAsync(buffer, limit.Token).ConfigureAwait(false)) > 0)
                {
                    limit.CancelAfter(idleTime);
                    digest.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), limit.Token).ConfigureAwait(false);
                    written += read;
                    progress((int)Math.Min(100, written * 100 / Math.Max(1, releaseEntry.Size)));
                }
            }
        }

        if (!string.Equals(Convert.ToHexString(digest.GetHashAndReset()), releaseEntry.SHA256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(localFile);
            throw new InvalidDataException($"{releaseEntry.FileName} is not the one that was signed.");
        }
    }

    private bool IsSigned(byte[] sums, byte[] signature)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(publicKey);
        try
        {
            return key.VerifyData(sums, Convert.FromBase64String(Encoding.UTF8.GetString(signature).Trim()), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (FormatException)
        {
            // The page of a proxy rather than a signature.
            return false;
        }
    }

    private static string? FindDigest(string sums, string name) => sums.Split('\n')
        .Select(line => line.Split(' ', 2, StringSplitOptions.TrimEntries))
        .Where(parts => parts.Length == 2 && string.Equals(parts[1].TrimStart('*'), name, StringComparison.Ordinal))
        .Select(parts => parts[0])
        .FirstOrDefault();

    private async Task<byte[]> ReadListAsync(string name)
    {
        using var limit = new CancellationTokenSource(idleTime);
        using var response = await client.GetAsync(AddressOf(name), HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(MaximumListBytes, limit.Token).ConfigureAwait(false);
        return await response.Content.ReadAsByteArrayAsync(limit.Token).ConfigureAwait(false);
    }

    // A name only: a path would lead out of the folder.
    private Uri AddressOf(string name) => name.Contains('/', StringComparison.Ordinal) || name.Contains('\\', StringComparison.Ordinal)
        ? throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"{name} is not the name of a file."))
        : new Uri(_folder, Uri.EscapeDataString(name));
}
