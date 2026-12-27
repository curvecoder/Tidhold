using AwesomeAssertions;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

public sealed class RelativePathTests
{
    private static readonly FileNameRules Portable = new(PortableNames: true, MaximumPathLength: 100, IsWindows: false);
    private static readonly FileNameRules Permissive = new(PortableNames: false, MaximumPathLength: 100, IsWindows: false);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("/")]
    public void Parse_WhenTheTextIsEmptyOrASlash_ReturnsTheRoot(string? text)
    {
        var (path, error) = RelativePath.Parse(text, Portable);

        error.Should().BeNull();
        path.Should().Be(RelativePath.Root);
        RelativePath.Root.IsRoot.Should().BeTrue();
    }

    [Fact]
    public void Parse_WhenThePathHasSegments_KeepsThemWithoutOuterSlashes()
    {
        var path = Valid(RelativePath.Parse("/Photos/2026/beach.jpg/", Portable));

        path.Value.Should().Be("Photos/2026/beach.jpg");
        path.Segments.Should().Equal("Photos", "2026", "beach.jpg");
        path.Name.Should().Be("beach.jpg");
        path.Parent.Value.Should().Be("Photos/2026");
    }

    [Fact]
    public void Parse_WhenANameIsInDecomposedForm_StoresTheComposedForm()
    {
        var path = Valid(RelativePath.Parse("Cafe\u0301", Portable));

        path.Value.Should().Be("Caf\u00E9");
    }

    [Theory]
    [InlineData("..")]
    [InlineData("a/../b")]
    [InlineData("./a")]
    [InlineData("a//b")]
    [InlineData("a\\b")]
    [InlineData("..\\..\\windows")]
    [InlineData("a\u0000b")]
    [InlineData("a\u001Fb")]
    [InlineData("a\uFFFFb")]
    [InlineData("a\uFFFEb")]
    [InlineData("a\u202Egpj.exe")]
    [InlineData("a\u202Ab")]
    [InlineData("a\u2066b")]
    [InlineData("a\u2069b")]
    public void Parse_WhenASegmentCouldLeaveItsFolderOrIsNotText_RefusesItEvenWithoutPortableNames(string text)
    {
        var (path, error) = RelativePath.Parse(text, Permissive);

        path.Should().BeNull();
        error.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Parse_WhenANameHoldsALoneSurrogate_RefusesIt()
    {
        // Not theory data: xUnit replaces a lone surrogate with U+FFFD when it passes the value.
        var text = string.Concat("a", char.ConvertFromUtf32(0x1F600).AsSpan(0, 1), "b");

        RelativePath.Parse(text, Permissive).Path.Should().BeNull();
    }

    [Theory]
    [InlineData("a*b")]
    [InlineData("*name")]
    [InlineData("a?b")]
    [InlineData("a<b")]
    [InlineData("a|b")]
    [InlineData("a\"b")]
    [InlineData("name.")]
    [InlineData("name ")]
    [InlineData("CON")]
    [InlineData("con.txt")]
    [InlineData("Lpt1")]
    [InlineData("COM\u00B9")]
    [InlineData("lpt\u00B3.txt")]
    public void Parse_WhenANameIsRefusedByWindows_RefusesItWithPortableNames(string text)
    {
        var (portable, _) = RelativePath.Parse(text, Portable);
        var (permissive, _) = RelativePath.Parse(text, Permissive);

        portable.Should().BeNull();
        permissive.Should().NotBeNull();
    }

    [Fact]
    public void Parse_WhenTheServerRunsOnWindows_RefusesAColonEvenWithoutPortableNames()
    {
        var windows = Permissive with { IsWindows = true };

        RelativePath.Parse("notes:hidden", windows).Path.Should().BeNull();
        RelativePath.Parse("notes:hidden", Permissive).Path.Should().NotBeNull();
    }

    [Theory]
    [InlineData("nul")]
    [InlineData("CON")]
    [InlineData("com1.txt")]
    [InlineData("photos/aux")]
    public void Parse_WhenTheServerRunsOnWindows_RefusesADeviceNameEvenWithoutPortableNames(string text)
    {
        // Windows opens the device, not a file: "nul" would swallow an upload and "con" write to the console.
        RelativePath.Parse(text, Permissive with { IsWindows = true }).Path.Should().BeNull();
    }

    [Theory]
    [InlineData("name.")]
    [InlineData("...")]
    [InlineData("name ")]
    public void Parse_WhenTheServerRunsOnWindows_RefusesAFinalDotOrSpaceEvenWithoutPortableNames(string text)
    {
        // Windows drops them, so "name." would open "name" and "..." the folder itself.
        RelativePath.Parse(text, Permissive with { IsWindows = true }).Path.Should().BeNull();
    }

    [Fact]
    public void Parse_WhenANameIsLongerThan255Bytes_RefusesIt()
    {
        var name = new string('\u00E9', 128);

        RelativePath.Parse(name, Portable with { MaximumPathLength = 1000 }).Path.Should().BeNull();
    }

    [Fact]
    public void Parse_WhenThePathIsLongerThanTheSetting_RefusesIt()
    {
        RelativePath.Parse(string.Join('/', Enumerable.Repeat("abcdefghij", 10)), Portable).Path.Should().BeNull();
    }

    [Fact]
    public void Parse_WhenANameIsExactly255Bytes_AcceptsIt()
    {
        var (path, error) = RelativePath.Parse(new string('a', 255), Portable with { MaximumPathLength = 1000 });
        var (tooLong, tooLongError) = RelativePath.Parse(new string('a', 256), Portable with { MaximumPathLength = 1000 });

        path.Should().NotBeNull();
        error.Should().BeNull();
        tooLong.Should().BeNull();
        tooLongError.Should().Contain("255");
    }

    [Fact]
    public void Parse_WhenThePathIsExactlyTheSettingLong_AcceptsIt()
    {
        var exact = string.Join('/', Enumerable.Repeat("abcdefghi", 10)) + "j";
        var (tooLong, error) = RelativePath.Parse(exact + "x", Portable);

        RelativePath.Parse(exact, Portable).Path.Should().NotBeNull();
        tooLong.Should().BeNull();
        error.Should().Contain("100");
    }

    [Fact]
    public void NameAndParent_WhenRead_GiveTheLastNameAndTheFolderAbove()
    {
        var path = Valid(RelativePath.Parse("Photos/2026", Portable));

        path.Name.Should().Be("2026");
        path.Parent.Value.Should().Be("Photos");
        path.Parent.Parent.IsRoot.Should().BeTrue();
        RelativePath.Root.Name.Should().BeEmpty();
        RelativePath.Root.Parent.IsRoot.Should().BeTrue();
    }

    [Fact]
    public void Equals_WhenComparedWithNull_ReturnsFalse()
    {
        var path = Valid(RelativePath.Parse("Photos", Portable));

        path.Equals(null).Should().BeFalse();
    }

    [Fact]
    public void Append_WhenTheNameIsValid_AddsASegment()
    {
        var path = Valid(RelativePath.Root.Append("Photos", Portable));

        path.Value.Should().Be("Photos");
    }

    [Fact]
    public void Append_WhenTheNameHoldsASlash_RefusesIt()
    {
        RelativePath.Root.Append("a/b", Portable).Path.Should().BeNull();
    }

    private static RelativePath Valid((RelativePath? Path, string? Error) result)
    {
        result.Error.Should().BeNull();
        return result.Path ?? throw new InvalidOperationException("The path was refused.");
    }
}
