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

    [Theory]
    [InlineData("/mnt/data2/files", "/")]
    [InlineData("/mnt/data/files", "/mnt/data")]
    [InlineData("/mnt/data", "/mnt/data")]
    [InlineData("/srv", "/")]
    public void MountOf_WhenANameOnlyStartsLikeAMount_GivesTheDiskThatHoldsIt(string directory, string expected)
    {
        MountedDriveFreeSpaceReader.MountOf(directory, ["/", "/mnt/data"], StringComparison.Ordinal).Should().Be(expected);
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

    [Fact]
    public async Task HealthReady_WhenPolledTwiceWithinCacheDuration_ChecksTheDiskOnce()
    {
        var reader = new CountingFreeSpaceReader();
        using var factory = new TidholdServerFactory(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Health:CacheDuration"] = "00:01:00" },
            services => services.Replace(ServiceDescriptor.Singleton<IFreeSpaceReader>(reader)));
        using var client = factory.CreateClient();

        using var first = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), TestContext.Current.CancellationToken);
        using var second = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), TestContext.Current.CancellationToken);

        reader.Calls.Should().Be(1, "repeated polling must not repeat disk work");
    }

    [Fact]
    public void Start_WhenHealthCacheDurationIsNegative_FailsWithMessageNamingTheSetting()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Health:CacheDuration"] = "-00:00:01" });

        var start = () => factory.CreateClient();

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>()
            .Which.Message.Should().Contain("Tidhold:Health:CacheDuration");
    }

    private static TidholdServerFactory CreateFactory(long? availableBytes, string minimumMegabytes) =>
        new(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Storage:MinimumFreeSpaceMegabytes"] = minimumMegabytes },
            services => services.Replace(ServiceDescriptor.Singleton<IFreeSpaceReader>(new FixedFreeSpaceReader(availableBytes))));

    private sealed class FixedFreeSpaceReader(long? availableBytes) : IFreeSpaceReader
    {
        public long? GetAvailableBytes(string directory) => availableBytes;
    }

    private sealed class CountingFreeSpaceReader : IFreeSpaceReader
    {
        private int _calls;

        public int Calls => _calls;

        public long? GetAvailableBytes(string directory)
        {
            Interlocked.Increment(ref _calls);
            return 4096 * OneMegabyte;
        }
    }
}
