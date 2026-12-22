using AwesomeAssertions;
using Tidhold.Server.Hosting;

namespace Tidhold.Server.Tests;

/// <summary>
/// The Linux check of the request files tidholdctl leaves for the server's start (ADR 0040). It reads the owner and permissions
/// of the opened file, so it runs on Linux only.
/// </summary>
public sealed class RequestFileAuthorCheckTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("tidhold-request-");

    [Fact]
    public void Refusal_WhenTheFileBelongsToAnAccountOtherThanRoot_NamesTheOwner()
    {
        if (!OperatingSystem.IsLinux() || string.Equals(Environment.UserName, "root", StringComparison.Ordinal))
        {
            return;
        }

        var path = Path.Combine(_folder.FullName, "lockdown");
        File.WriteAllText(path, "start\n");
        using var file = File.OpenHandle(path);

        var refusal = new LinuxRequestFileAuthorCheck().Refusal(path, file);

        refusal.Should().Contain("not to root");
    }

    [Fact]
    public void Refusal_WhenThePathIsALink_RefusesItWithoutFollowingIt()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var target = Path.Combine(_folder.FullName, "target");
        File.WriteAllText(target, "start\n");
        var path = Path.Combine(_folder.FullName, "lockdown");
        File.CreateSymbolicLink(path, target);
        using var file = File.OpenHandle(path);

        var refusal = new LinuxRequestFileAuthorCheck().Refusal(path, file);

        refusal.Should().Contain("link");
    }

    public void Dispose() => _folder.Delete(recursive: true);
}
