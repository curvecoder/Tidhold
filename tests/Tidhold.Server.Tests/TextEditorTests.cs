using System.Net;
using AwesomeAssertions;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Tests;

/// <summary>What the interface's text editor may open, from the settings (ADR 0044).</summary>
public sealed class TextEditorTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Capabilities_WhenSignedIn_GiveTheExtensionsAndTheLargestSize()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var capabilities = await ana.GetJsonAsync("/api/files/editor");

        capabilities.GetProperty("extensions").EnumerateArray().Select(item => item.GetString()).Should().Contain([".txt", ".md"]);
        capabilities.GetProperty("maximumBytes").GetInt64().Should().Be(1_048_576);
    }

    [Fact]
    public async Task Capabilities_WhenTheSettingsChangeThem_FollowTheSettings()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:TextEditor:MaximumBytes"] = "2048",
        });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var capabilities = await ana.GetJsonAsync("/api/files/editor");

        capabilities.GetProperty("maximumBytes").GetInt64().Should().Be(2048);
    }

    [Fact]
    public async Task Capabilities_WithoutASession_AreRefused()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/files/editor", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("MaximumBytes", "0")]
    [InlineData("MaximumBytes", "67108865")]
    [InlineData("Extensions:0", "txt")]
    public void Start_WhenATextEditorSettingIsNotValid_FailsNamingIt(string name, string value)
    {
        var key = "Tidhold:TextEditor:" + name.Split(':')[0];
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:TextEditor:" + name] = value });

        var start = () => factory.CreateClient();

        start.Should().Throw<OptionsValidationException>().Which.Message.Should().Contain(key);
    }
}
