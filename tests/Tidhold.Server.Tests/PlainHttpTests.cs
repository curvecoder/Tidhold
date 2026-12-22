using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http;

namespace Tidhold.Server.Tests;

/// <summary>
/// The server opened in plain HTTP, without the reverse proxy in front, answers a page that says how to reach it instead of a
/// bare error: its session and anti-forgery cookies need HTTPS (ADR 0048).
/// </summary>
public sealed class PlainHttpTests
{
    private const string ProxyAddress = "10.0.0.1";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static TidholdServerFactory CreateFactory() => new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Tidhold:ReverseProxy:KnownProxies:0"] = ProxyAddress,
    });

    [Fact]
    public async Task Page_WhenABrowserOpensItInPlainHttp_Answers400WithAPageThatSaysHowToReachTheServer()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(Navigation("/", "en"), Token);
        var page = await response.Content.ReadAsStringAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("text/html");
        page.Should().Contain("https://").And.Contain("Tidhold:ReverseProxy:KnownProxies").And.Contain("X-Forwarded-Proto");
        page.Should().NotContain(ProxyAddress, "the page must not tell which proxies the server trusts");
        page.Should().NotContain("<script").And.NotContain("style=", "the page follows the content security policy");
    }

    [Fact]
    public async Task Page_WhenTheBrowserAsksForFrench_AnswersInFrench()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(Navigation("/files", "fr-FR,fr;q=0.9"), Token);
        var page = await response.Content.ReadAsStringAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        page.Should().Contain("lang=\"fr\"").And.Contain("adresse HTTPS");
    }

    [Fact]
    public async Task State_WhenTheInterfaceAsksInPlainHttp_Answers400WithAProblemInsteadOf500()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/auth/state", UriKind.Relative), Token);
        var problem = await response.ReadJsonAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("application/problem+json");
        problem.GetProperty("detail").GetString().Should().Contain("Tidhold:ReverseProxy:KnownProxies");
    }

    [Fact]
    public async Task SignIn_WhenSentInPlainHttp_Answers400WithAProblemInsteadOf500()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = new StringContent("{\"userName\":\"ana\",\"password\":\"x\"}", Encoding.UTF8, "application/json"),
        };
        request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("fr"));

        using var response = await client.SendAsync(request, Token);
        var problem = await response.ReadJsonAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.GetProperty("title").GetString().Should().Contain("HTTPS");
        problem.GetProperty("detail").GetString().Should().Contain("adresse HTTPS");
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_WhenAskedInPlainHttp_StillAnswers200(string path)
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(Navigation(path, "en"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK, "tidholdctl and the monitoring read the health of the server on its own address");
    }

    [Fact]
    public async Task Api_WhenAProtectedRouteIsAskedInPlainHttpWithoutSession_StillAnswers401()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/account/security", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "tidholdctl checks after an update that the API refuses a call without sign-in");
    }

    [Fact]
    public async Task Page_WhenTheDeclaredProxyForwardsHttps_ServesTheInterface()
    {
        using var factory = CreateFactory();

        var context = await factory.Server.SendAsync(
            request =>
            {
                request.Connection.RemoteIpAddress = IPAddress.Parse(ProxyAddress);
                request.Request.Method = HttpMethods.Get;
                request.Request.Path = "/";
                request.Request.Headers.Accept = "text/html";
                request.Request.Headers["X-Forwarded-For"] = "203.0.113.7";
                request.Request.Headers["X-Forwarded-Proto"] = "https";
            },
            Token);

        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task Page_WhenAnUndeclaredProxyForwardsHttps_Answers400()
    {
        using var factory = CreateFactory();

        var context = await factory.Server.SendAsync(
            request =>
            {
                request.Connection.RemoteIpAddress = IPAddress.Parse("172.18.0.5");
                request.Request.Method = HttpMethods.Get;
                request.Request.Path = "/";
                request.Request.Headers.Accept = "text/html";
                request.Request.Headers["X-Forwarded-For"] = "203.0.113.7";
                request.Request.Headers["X-Forwarded-Proto"] = "https";
            },
            Token);

        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest, "a proxy that is not declared cannot vouch for HTTPS");
    }

    private static HttpRequestMessage Navigation(string path, string language)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
        request.Headers.TryAddWithoutValidation("Accept-Language", language);
        return request;
    }
}
