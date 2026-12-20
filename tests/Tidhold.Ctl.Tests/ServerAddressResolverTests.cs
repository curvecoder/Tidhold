using AwesomeAssertions;

namespace Tidhold.Ctl.Tests;

public sealed class ServerAddressResolverTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("tidholdctl-address-").FullName;

    [Fact]
    public void Resolve_WhenTheServerSettingsNameUrls_UsesTheirFirstAddress()
    {
        var file = Write("""{ "Urls": "http://192.168.68.105:5000;http://127.0.0.1:5001" }""");

        var address = ServerAddressResolver.Resolve(Options(file));

        address.Should().Be(new Uri("http://192.168.68.105:5000"));
    }

    [Theory]
    [InlineData("http://0.0.0.0:5000", "http://127.0.0.1:5000/")]
    [InlineData("http://*:5000", "http://127.0.0.1:5000/")]
    [InlineData("http://+:5000", "http://127.0.0.1:5000/")]
    [InlineData("http://[::]:5000", "http://[::1]:5000/")]
    public void Resolve_WhenTheServerListensOnEveryAddress_UsesLoopback(string urls, string expected)
    {
        var file = Write($$"""{ "Urls": "{{urls}}" }""");

        var address = ServerAddressResolver.Resolve(Options(file));

        address.Should().Be(new Uri(expected));
    }

    [Fact]
    public void Resolve_WhenTheServerSettingsHaveNoUrls_UsesServerAddress()
    {
        var file = Write("""{ "Tidhold": { } }""");

        var address = ServerAddressResolver.Resolve(Options(file));

        address.Should().Be(new Uri("http://127.0.0.1:5000"));
    }

    [Fact]
    public void Resolve_WhenTheServerSettingsFileIsMissing_UsesServerAddress()
    {
        var address = ServerAddressResolver.Resolve(Options(Path.Combine(_folder, "missing.json")));

        address.Should().Be(new Uri("http://127.0.0.1:5000"));
    }

    [Fact]
    public void Resolve_WhenUrlsIsNotAnAddress_ThrowsNamingTheFile()
    {
        var file = Write("""{ "Urls": "localhost-5000" }""");

        var resolve = () => ServerAddressResolver.Resolve(Options(file));

        resolve.Should().Throw<InvalidOperationException>().Which.Message.Should().Contain(file).And.Contain("Urls");
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Write(string json)
    {
        var file = Path.Combine(_folder, $"{Guid.NewGuid():N}.json");
        File.WriteAllText(file, json);
        return file;
    }

    private static ReleasesOptions Options(string serverSettingsFile) =>
        new() { ServerAddress = "http://127.0.0.1:5000", ServerSettingsFile = serverSettingsFile };
}
