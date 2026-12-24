using AwesomeAssertions;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

/// <summary>
/// A link placed below a storage location may lead out of it, so every existing component of a path is checked, from the
/// location down to the entry (ADR 0008).
/// </summary>
public sealed class LinkBelowTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("tidhold-links-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task HasLinkBelow_WhenAFolderOnTheWayIsALink_ReturnsTrue()
    {
        var location = _folder.CreateSubdirectory("location").FullName;
        var outside = _folder.CreateSubdirectory("outside").FullName;
        await File.WriteAllTextAsync(Path.Combine(outside, "secret.txt"), "secret", Token);
        Directory.CreateDirectory(Path.Combine(location, "Photos"));
        var link = Path.Combine(location, "Photos", "away");
        await DirectoryLink.CreateAsync(link, outside, Token);
        try
        {
            var found = FileAccessPolicy.HasLinkBelow(location, Path.Combine(link, "secret.txt"));

            found.Should().BeTrue();
        }
        finally
        {
            // Removing the link first keeps the recursive cleanup from walking into the folder it points to.
            Directory.Delete(link);
        }
    }

    [Fact]
    public async Task HasLinkBelow_WhenEveryComponentIsAPlainEntry_ReturnsFalse()
    {
        var location = _folder.CreateSubdirectory("location").FullName;
        Directory.CreateDirectory(Path.Combine(location, "Photos"));
        await File.WriteAllTextAsync(Path.Combine(location, "Photos", "beach.jpg"), "image", Token);

        FileAccessPolicy.HasLinkBelow(location, Path.Combine(location, "Photos", "beach.jpg")).Should().BeFalse();
        FileAccessPolicy.HasLinkBelow(location, Path.Combine(location, "Photos", "missing", "new.txt")).Should().BeFalse();
    }

    [Fact]
    public async Task HasLinkBelow_WhenTheFileItselfIsALink_ReturnsTrue()
    {
        // Windows gives file links to administrators only. The servers this guards run on Linux.
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var location = _folder.CreateSubdirectory("location").FullName;
        var outside = Path.Combine(_folder.FullName, "secret.txt");
        await File.WriteAllTextAsync(outside, "secret", Token);
        File.CreateSymbolicLink(Path.Combine(location, "notes.txt"), outside);

        FileAccessPolicy.HasLinkBelow(location, Path.Combine(location, "notes.txt")).Should().BeTrue();
    }

    public void Dispose() => _folder.Delete(recursive: true);
}
