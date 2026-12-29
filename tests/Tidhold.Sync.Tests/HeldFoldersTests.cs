using AwesomeAssertions;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Tests;

/// <summary>What stays in memory of the folder must give back exactly what was put in it.</summary>
public sealed class HeldFoldersTests
{
    private static readonly string Broken = "broken \uD800 name";

    [Theory]
    [InlineData("plain.txt")]
    [InlineData("été à Noël.txt")]
    [InlineData("\U0001F600.png")]
    [InlineData("名前")]
    public void Read_WhenAFolderWasSet_ReturnsTheSameEntries(string name)
    {
        var held = new HeldFolders();
        Dictionary<string, LocalEntry> entries = new(StringComparer.Ordinal)
        {
            ["a/" + name] = new LocalEntry(EntryKind.File, "12-638000000000000000"),
            ["a/below"] = new LocalEntry(EntryKind.Folder),
            ["a/closed"] = new LocalEntry(EntryKind.Unavailable),
        };

        held.Set("a", entries);

        held.Read("a").Should().BeEquivalentTo(entries);
        held.Find("a/" + name).Should().Be(entries["a/" + name]);
        held.Find("a/other").Should().BeNull();
        held.Read("b").Should().BeNull();
    }

    [Fact]
    public void Read_WhenANameIsNotValidUnicode_ReturnsItAsItIs()
    {
        var held = new HeldFolders();
        held.Set(string.Empty, [new(Broken, new LocalEntry(EntryKind.Unavailable)), new("broken \uFFFD name", new LocalEntry(EntryKind.File, "1-1"))]);

        held.Find(Broken).Should().Be(new LocalEntry(EntryKind.Unavailable));
        held.Find("broken \uFFFD name").Should().Be(new LocalEntry(EntryKind.File, "1-1"));
        held.ToEntries().Keys.Should().BeEquivalentTo(Broken, "broken \uFFFD name");
    }

    [Fact]
    public void Remove_WhenAFolderIsHeld_ReturnsItsPathsAndForgetsIt()
    {
        var held = new HeldFolders();
        held.Set("a", [new("a/b", new LocalEntry(EntryKind.File, "1-1"))]);
        held.SetEntry("a/c", new LocalEntry(EntryKind.Folder));

        held.Remove("a").Should().BeEquivalentTo("a/b", "a/c");
        held.Remove("a").Should().BeNull();
        held.Contains("a").Should().BeFalse();
    }
}
