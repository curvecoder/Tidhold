using System.Net;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

public sealed class HealthEndpointsTests
{
    [Fact]
    public async Task HealthLive_WhenServerRuns_ReturnsHealthy()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("Healthy");
    }

    [Fact]
    public async Task HealthReady_WhenDataDirectoryIsWritable_ReturnsHealthy()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("Healthy");
    }

    [Fact]
    public async Task HealthReady_WhenDataDirectoryDisappears_ReturnsServiceUnavailable()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();
        Directory.Delete(factory.DataDirectory, recursive: true);

        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("Unhealthy");
    }

    [Fact]
    public async Task HealthLive_WhenDataDirectoryDisappears_StillReturnsHealthy()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();
        Directory.Delete(factory.DataDirectory, recursive: true);

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
