using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

public sealed class ErrorResponsesTests
{
    [Fact]
    public async Task Api_WhenRouteDoesNotExist_ReturnsProblemDetailsWithTraceId()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/unknown", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("\"traceId\"");
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("{}")]
    public async Task Api_WhenTheBodyCannotBeRead_Answers400WithProblemDetails(string body)
    {
        using var factory = new TidholdServerFactory();
        using var session = await ApiSession.StartAsync(factory, TestContext.Current.CancellationToken);
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/auth/sign-in", UriKind.Relative)) { Content = content };
        request.Headers.Add(ApiSession.AntiforgeryHeader, session.AntiforgeryToken);

        using var response = await session.Client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("application/problem+json");
    }

    [Theory]
    [InlineData("GET", "/api/trash", HttpStatusCode.Unauthorized)]
    [InlineData("GET", "/api/v1/files/list", HttpStatusCode.Unauthorized)]
    public async Task Api_WhenAnErrorHasNoBody_AnswersProblemDetails(string method, string path, HttpStatusCode expected)
    {
        using var factory = new TidholdServerFactory();
        using var session = await ApiSession.StartAsync(factory, TestContext.Current.CancellationToken);
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));
        request.Headers.Add(ApiSession.AntiforgeryHeader, session.AntiforgeryToken);
        request.Headers.Accept.ParseAdd("text/html");

        using var response = await session.Client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(expected);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain($"\"status\":{(int)expected}");
    }

    [Fact]
    public async Task Api_WhenTheItemDoesNotExist_Answers404WithProblemDetails()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, TestContext.Current.CancellationToken);

        administrator.Client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("fr");

        using var response = await administrator.DeleteAsync($"/api/account/api-tokens/{Guid.NewGuid()}", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var problem = await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>(TestContext.Current.CancellationToken);
        (problem?.Title).Should().Be("Cet élément n'existe pas, ou vous n'y avez pas accès.");
    }
}
