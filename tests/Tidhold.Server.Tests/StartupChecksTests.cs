using AwesomeAssertions;

namespace Tidhold.Server.Tests;

public sealed class StartupChecksTests
{
    [Fact]
    public void Start_WhenDataDirectoryIsAFile_FailsWithMessageNamingTheDirectory()
    {
        var blockingFile = Path.Combine(Path.GetTempPath(), $"tidhold-file-{Guid.NewGuid():N}");
        File.WriteAllText(blockingFile, "not a directory");
        try
        {
            using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Tidhold:Storage:DataDirectory"] = blockingFile,
            });

            var start = () => factory.CreateClient();

            start.Should().Throw<InvalidOperationException>()
                .Which.Message.Should().Contain(blockingFile).And.Contain("Tidhold:Storage:DataDirectory");
        }
        finally
        {
            File.Delete(blockingFile);
        }
    }

    [Fact]
    public void Start_WhenDataDirectoryDoesNotExist_CreatesIt()
    {
        using var factory = new TidholdServerFactory();
        var missing = Path.Combine(factory.DataDirectory, "first-run");
        using var withMissingDirectory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Storage:DataDirectory"] = missing,
        });

        using var client = withMissingDirectory.CreateClient();

        Directory.Exists(missing).Should().BeTrue();
    }
}
