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
}
