using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Tidhold.Server.Accounts;

namespace Tidhold.Server.Tests;

/// <summary>The interface language each account chooses (ADR 0025).</summary>
public sealed class LanguagePreferenceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SetLanguage_WhenValid_IsReturnedWithTheSignInState()
    {
        using var factory = new TidholdServerFactory();
        using var bob = await SignInAsync(factory);

        using var set = await SetAsync(bob, "fr");
        var state = await bob.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(new Uri("/api/auth/state", UriKind.Relative), Token);

        set.StatusCode.Should().Be(HttpStatusCode.NoContent);
        state.GetProperty("user").GetProperty("language").GetString().Should().Be("fr");
    }

    [Fact]
    public async Task SetLanguage_WhenEmpty_ReturnsToTheBrowserLanguage()
    {
        using var factory = new TidholdServerFactory();
        using var bob = await SignInAsync(factory);
        (await SetAsync(bob, "fr")).Dispose();

        using var reset = await SetAsync(bob, null);
        var profile = await bob.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(new Uri("/api/account", UriKind.Relative), Token);

        reset.StatusCode.Should().Be(HttpStatusCode.NoContent);
        profile.GetProperty("language").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
    }

    [Theory]
    [InlineData("../en")]
    [InlineData("f")]
    [InlineData("fr_FR")]
    [InlineData("<script>")]
    [InlineData("en-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task SetLanguage_WhenNotALanguageTag_Answers400(string language)
    {
        using var factory = new TidholdServerFactory();
        using var bob = await SignInAsync(factory);

        using var response = await SetAsync(bob, language);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("fr", true)]
    [InlineData("en-GB", true)]
    [InlineData("pt-BR", true)]
    [InlineData("zh-Hant-TW", true)]
    [InlineData("FR", false)]
    [InlineData("", false)]
    [InlineData("en--GB", false)]
    public void TryParse_WhenGivenAText_AcceptsOnlyLanguageTags(string text, bool expected)
    {
        LanguageTag.TryParse(text, out _).Should().Be(expected);
    }

    private static async Task<ApiSession> SignInAsync(TidholdServerFactory factory)
    {
        await factory.CreateUserAsync("bob");
        var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync("bob", AccountSeeder.Password, Token)).Dispose();
        return session;
    }

    private static Task<HttpResponseMessage> SetAsync(ApiSession session, string? language) =>
        session.SendContentAsync(HttpMethod.Put, "/api/account/language", JsonContent.Create(new { language }), Token);
}
