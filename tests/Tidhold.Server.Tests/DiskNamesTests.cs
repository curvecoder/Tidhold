using AwesomeAssertions;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

/// <summary>One folder under several names, as some disks allow (ADR 0076).</summary>
public sealed class DiskNamesTests : IDisposable
{
    private readonly DirectoryInfo _home = Directory.CreateTempSubdirectory("tidhold-names-");

    public DiskNamesTests() => _home.CreateSubdirectory("Family/Photos");

    [Theory]
    [InlineData("Family/photos/a.jpg")]
    [InlineData("FAMILY")]
    [InlineData("Family/Photos./a.jpg")]
    public void MeetUnderAnotherName_WhenTheDiskTakesItForTheSameFolder_IsTrue(string path)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only the disks of Windows take these names for one.");

        DiskNames.MeetUnderAnotherName(_home.FullName, path, "Family/Photos").Should().BeTrue();
    }

    [Theory]
    [InlineData("Family/Photos/a.jpg")]
    [InlineData("Family/photo~1")]
    [InlineData("Work/Photos")]
    [InlineData("Family/Letters/a.txt")]
    public void MeetUnderAnotherName_WhenItIsWrittenTheSameOrIsAnotherPlace_IsFalse(string path)
    {
        DiskNames.MeetUnderAnotherName(_home.FullName, path, "Family/Photos").Should().BeFalse();
    }

    [Fact]
    public void MeetUnderAnotherName_WhenTheDiskHoldsBothNames_IsFalse()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows takes both names for one.");
        _home.CreateSubdirectory("Family/photos");

        DiskNames.MeetUnderAnotherName(_home.FullName, "Family/photos/a.jpg", "Family/Photos").Should().BeFalse();
    }

    [Fact]
    public void RealPathOf_WhenTheCaseDiffers_GivesTheNamesOfTheDisk()
    {
        DiskNames.RealPathOf(_home.FullName, "family/PHOTOS").Should().Be("Family/Photos");
        DiskNames.RealPathOf(_home.FullName, "Family/other").Should().BeNull();
    }

    public void Dispose() => _home.Delete(recursive: true);
}
