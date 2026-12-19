using System.Net;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Tests;

public sealed class FreeSpaceTests
{
    private const long OneMegabyte = 1024 * 1024;

    [Fact]
    public async Task HealthReady_WhenFreeSpaceIsBelowMinimum_ReturnsDegraded()
    {
        using var factory = CreateFactory(availableBytes: 10 * OneMegabyte, minimumMegabytes: "1024");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("Degraded");
    }

    [Fact]
    public async Task HealthReady_WhenFreeSpaceIsAboveMinimum_ReturnsHealthy()
    {
        using var factory = CreateFactory(availableBytes: 2048 * OneMegabyte, minimumMegabytes: "1024");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), TestContext.Current.CancellationToken);

        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("Healthy");
    }

    [Fact]
    public async Task HealthReady_WhenFreeSpaceCannotBeRead_ReturnsDegraded()
    {
        using var factory = CreateFactory(availableBytes: null, minimumMegabytes: "1024");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), TestContext.Current.CancellationToken);

        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("Degraded");
    }

    [Fact]
    public void Start_WhenMinimumFreeSpaceIsNegative_FailsWithMessageNamingTheSetting()
    {
        using var factory = CreateFactory(availableBytes: 0, minimumMegabytes: "-1");

        var start = () => factory.CreateClient();

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>()
            .Which.Message.Should().Contain("Tidhold:Storage:MinimumFreeSpaceMegabytes");
    }

    private static TidholdServerFactory CreateFactory(long? availableBytes, string minimumMegabytes) =>
        new(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Storage:MinimumFreeSpaceMegabytes"] = minimumMegabytes },
            services => services.Replace(ServiceDescriptor.Singleton<IFreeSpaceReader>(new FixedFreeSpaceReader(availableBytes))));

    private sealed class FixedFreeSpaceReader(long? availableBytes) : IFreeSpaceReader
    {
        public long? GetAvailableBytes(string directory) => availableBytes;
    }
}
