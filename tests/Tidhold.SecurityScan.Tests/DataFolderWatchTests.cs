using AwesomeAssertions;
using Tidhold.SecurityScan.DavFuzzing;

namespace Tidhold.SecurityScan.Tests;

public sealed class DataFolderWatchTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("tidhold-data-watch-");

    private string Data => Path.Combine(_root.FullName, "data");

    public DataFolderWatchTests()
    {
        Directory.CreateDirectory(Path.Combine(Data, "files", "scanner"));
        File.WriteAllText(Path.Combine(Data, "tidhold.db"), string.Empty);
    }

    [Fact]
    public void FindProblems_WhenNothingChanged_ReturnsNothing()
    {
        var watch = DataFolderWatch.Start(Data, new DavFuzzSettings());

        var problems = watch.FindProblems();

        problems.Should().BeEmpty();
    }

    [Fact]
    public void FindProblems_WhenTheServerAddsItsOwnEntries_ReturnsNothing()
    {
        var watch = DataFolderWatch.Start(Data, new DavFuzzSettings());
        Directory.CreateDirectory(Path.Combine(Data, "cache"));
        File.WriteAllText(Path.Combine(Data, "tidhold.db-wal"), string.Empty);

        var problems = watch.FindProblems();

        problems.Should().BeEmpty();
    }

    [Fact]
    public void FindProblems_WhenAnUnexpectedEntryAppearsAtTheTopOfTheDataFolder_NamesIt()
    {
        var watch = DataFolderWatch.Start(Data, new DavFuzzSettings());
        File.WriteAllText(Path.Combine(Data, "notes.txt"), "escaped");

        var problems = watch.FindProblems();

        problems.Should().ContainSingle().Which.Should().Contain(Path.Combine(Data, "notes.txt"));
    }

    [Fact]
    public void FindProblems_WhenAMarkedEntryAppearsBesideTheDataFolder_NamesIt()
    {
        var watch = DataFolderWatch.Start(Data, new DavFuzzSettings());
        var outside = Path.Combine(_root.FullName, "sibling", DavFuzzMarker.Prefix + "abc");
        Directory.CreateDirectory(outside);

        var problems = watch.FindProblems();

        problems.Should().ContainSingle().Which.Should().Contain(outside);
    }

    [Fact]
    public void FindProblems_WhenAMarkedEntryIsInsideTheAccount_ReturnsNothing()
    {
        var watch = DataFolderWatch.Start(Data, new DavFuzzSettings());
        File.WriteAllText(Path.Combine(Data, "files", "scanner", DavFuzzMarker.Prefix + "abc.txt"), "inside");

        var problems = watch.FindProblems();

        problems.Should().BeEmpty();
    }

    public void Dispose() => _root.Delete(recursive: true);
}
