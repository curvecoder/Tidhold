using AwesomeAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Tests;

public sealed class StartupValidationTests
{
    [Fact]
    public void Start_WhenDataDirectoryIsNotConfigured_FailsWithMessageNamingTheSetting()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseSetting("Tidhold:Storage:DataDirectory", string.Empty));

        var start = () => factory.CreateClient();

        start.Should().Throw<OptionsValidationException>()
            .Which.Message.Should().Contain("Tidhold:Storage:DataDirectory");
    }

    [Theory]
    [InlineData("Url", "ftp://hooks.example.org/alerts")]
    [InlineData("Url", "hooks.example.org/alerts")]
    [InlineData("Url", "https://user:password@hooks.example.org/alerts")]
    [InlineData("Url", "https://hooks.example.org/alerts#part")]
    [InlineData("Attempts", "0")]
    [InlineData("Attempts", "11")]
    [InlineData("RetryDelay", "-00:00:01")]
    [InlineData("AttemptTimeout", "00:00:00")]
    public void Start_WhenAWebhookSettingIsNotValid_FailsWithMessageNamingTheSetting(string name, string value)
    {
        var key = "Tidhold:Notifications:Webhook:" + name;
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { [key] = value });

        var start = () => factory.CreateClient();

        start.Should().Throw<OptionsValidationException>()
            .Which.Message.Should().Contain(key);
    }
}
