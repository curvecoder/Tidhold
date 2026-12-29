using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Tidhold.Server.Localization;

namespace Tidhold.Server.Tests;

/// <summary>Texts the server writes, in the language the request asks for (ADR 0031).</summary>
public sealed class ServerTextsTests
{
    private static readonly ServerTexts Texts = new(new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["server.locked"] = "This file is locked.",
            ["server.too-large"] = "A file cannot be larger than {maximum} bytes.",
            ["app.title"] = "Files",
        },
        ["fr"] = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["server.locked"] = "Ce fichier est verrouillé.",
            ["server.too-large"] = "Un fichier ne peut pas dépasser {maximum} octets.",
            ["app.title"] = "Fichiers",
        },
    });

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Translate_WhenTheTextHasATranslation_ReturnsIt()
    {
        Texts.Translate("This file is locked.", "fr").Should().Be("Ce fichier est verrouillé.");
    }

    [Fact]
    public void Translate_WhenTwoSentencesMatch_TakesTheMorePreciseOne()
    {
        var texts = new ServerTexts(new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = new Dictionary<string, string>(StringComparer.Ordinal) { ["server.any"] = "{actor} changed {name}.", ["server.own"] = "A device changed {name}." },
            ["fr"] = new Dictionary<string, string>(StringComparer.Ordinal) { ["server.any"] = "{actor} a modifié {name}.", ["server.own"] = "Un appareil a modifié {name}." },
        });

        texts.Translate("A device changed Photos.", "fr").Should().Be("Un appareil a modifié Photos.");
        texts.Translate("Ben changed Photos.", "fr").Should().Be("Ben a modifié Photos.");
    }

    [Fact]
    public void Translate_WhenTheTextHoldsAValue_PutsTheValueInTheTranslation()
    {
        Texts.Translate("A file cannot be larger than 1048576 bytes.", "fr").Should().Be("Un fichier ne peut pas dépasser 1048576 octets.");
    }

    [Theory]
    [InlineData("Something no file knows.", "fr")]
    [InlineData("This file is locked.", "de")]
    [InlineData("Files", "fr")]
    public void Translate_WhenThereIsNoServerTranslation_ReturnsTheTextAsItIs(string text, string language)
    {
        Texts.Translate(text, language).Should().Be(text);
    }

    [Theory]
    [InlineData("fr-FR,fr;q=0.9,en;q=0.8", "fr")]
    [InlineData("de,fr;q=0.5", "fr")]
    [InlineData("de", "en")]
    [InlineData("", "en")]
    public void LanguageOf_WhenTheRequestAsksForLanguages_PicksTheFirstWithAFile(string header, string expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.AcceptLanguage = header;

        Texts.LanguageOf(context.Request).Should().Be(expected);
    }

    [Fact]
    public async Task Problem_WhenTheRequestAsksForFrench_IsWrittenInFrench()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/files/list?path=..%2Fsecret");
        request.Headers.AcceptLanguage.ParseAdd("fr");

        using var response = await ana.Api.Client.SendAsync(request, Token);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.GetProperty("title").GetString().Should().Be("Le chemin n'est pas valide.");
    }
}
