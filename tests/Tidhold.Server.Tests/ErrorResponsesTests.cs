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
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("\"traceId\"");
    }
}
