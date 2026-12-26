using System.Net;
using System.Security.Cryptography;
using System.Text;
using AwesomeAssertions;
using Tidhold.Sync.Desktop.Desk;
using Velopack;
using Velopack.Logging;

namespace Tidhold.Sync.Desktop.Tests;

public sealed class SignedUpdateSourceTests : IDisposable
{
    private const string Package = "TidholdSync-2.0.0-win-x64-full.nupkg";
    private const string List = "releases.win-x64.json";
    private const string Sums = "SHA256SUMS.txt";

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal);
    private readonly DirectoryInfo _place = Directory.CreateTempSubdirectory("tidhold-updates-");
    private readonly HttpClient _client;

    public SignedUpdateSourceTests()
    {
        _client = new HttpClient(new Folder(_files));
        var package = "the new version"u8.ToArray();
        _files[Package] = package;
        _files[List] = Encoding.UTF8.GetBytes($$"""{"Assets":[{"PackageId":"TidholdSync","Version":"2.0.0","Type":"Full","FileName":"{{Package}}","SHA1":"","SHA256":"{{Convert.ToHexString(SHA256.HashData(package))}}","Size":{{package.Length}}}]}""");
        Sign($"{DigestOf(List)}  {List}\n");
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Target => Path.Combine(_place.FullName, "package");

    private SignedUpdateSource Source => new(_client, new UriBuilder(Uri.UriSchemeHttps, "updates.test") { Path = "latest" }.Uri, _key.ExportSubjectPublicKeyInfoPem(), TimeSpan.FromSeconds(30));

    [Fact]
    public async Task Update_WhenTheKeySignedIt_IsDownloaded()
    {
        var feed = await FeedAsync();
        await DownloadAsync(feed.Assets.Single());

        (await File.ReadAllTextAsync(Target, Token)).Should().Be("the new version");
    }

    [Fact]
    public async Task GetReleaseFeed_WhenAnotherKeySignedIt_Refuses()
    {
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        _files[Sums + ".sig"] = Signature(other, _files[Sums]);

        await FluentActions.Awaiting(FeedAsync).Should().ThrowAsync<InvalidDataException>().WithMessage("*not signed*");
    }

    [Fact]
    public Task GetReleaseFeed_WhenTheSignatureIsNoText_Refuses()
    {
        _files[Sums + ".sig"] = "<html>"u8.ToArray();

        return FluentActions.Awaiting(FeedAsync).Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public Task GetReleaseFeed_WhenTheListWasChanged_Refuses()
    {
        _files[List] = [.. _files[List], (byte)' '];

        return FluentActions.Awaiting(FeedAsync).Should().ThrowAsync<InvalidDataException>().WithMessage($"*{List}*");
    }

    [Fact]
    public async Task GetReleaseFeed_WhenTheReleaseIsOfTheServerAlone_IsEmpty()
    {
        Sign("00  tidhold-2.0.0-linux-x64.tar.gz\n");

        (await FeedAsync()).Assets.Should().BeEmpty();
    }

    [Theory]
    [InlineData("another version")]
    [InlineData("the new versio")]
    [InlineData("the new version, and more")]
    public async Task DownloadReleaseEntry_WhenThePackageWasChanged_KeepsNothing(string content)
    {
        var entry = (await FeedAsync()).Assets.Single();
        _files[Package] = Encoding.UTF8.GetBytes(content);

        await FluentActions.Awaiting(() => DownloadAsync(entry)).Should().ThrowAsync<InvalidDataException>().WithMessage($"*{Package}*");
        File.Exists(Target).Should().BeFalse();
    }

    [Fact]
    public Task DownloadReleaseEntry_WhenTheNameIsAPath_Refuses()
    {
        return FluentActions.Awaiting(() => DownloadAsync(new VelopackAsset { FileName = "../other", SHA256 = "00", Size = 1 })).Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public void PublicKey_WhenRead_IsTheOneOfTheReleases()
    {
        using var key = ECDsa.Create();

        key.ImportFromPem(AppUpdates.ReadPublicKey());

        key.KeySize.Should().Be(256);
    }

    public void Dispose()
    {
        _client.Dispose();
        _key.Dispose();
        _place.Delete(recursive: true);
    }

    private static byte[] Signature(ECDsa key, byte[] content) => Encoding.UTF8.GetBytes(Convert.ToBase64String(key.SignData(content, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)) + "\n");

    private string DigestOf(string name) => Convert.ToHexStringLower(SHA256.HashData(_files[name]));

    private void Sign(string sums)
    {
        _files[Sums] = Encoding.UTF8.GetBytes(sums);
        _files[Sums + ".sig"] = Signature(_key, _files[Sums]);
    }

    private Task<VelopackAssetFeed> FeedAsync() => Source.GetReleaseFeed(new NullVelopackLogger(), "TidholdSync", "win-x64");

    private Task DownloadAsync(VelopackAsset entry) => Source.DownloadReleaseEntry(new NullVelopackLogger(), entry, Target, _ => { }, Token);

    private sealed class Folder(Dictionary<string, byte[]> files) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(files.TryGetValue(Path.GetFileName(request.RequestUri?.AbsolutePath ?? string.Empty), out var content)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private sealed class NullVelopackLogger : IVelopackLogger
    {
        public void Log(VelopackLogLevel logLevel, string? message, Exception? exception)
        {
            // Nothing to keep.
        }
    }
}
