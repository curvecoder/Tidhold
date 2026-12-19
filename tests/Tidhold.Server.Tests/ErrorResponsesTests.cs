using System.Net;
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
}
