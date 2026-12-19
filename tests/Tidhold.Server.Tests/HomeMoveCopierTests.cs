using AwesomeAssertions;
using Microsoft.Extensions.Options;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

/// <summary>The copy of a home to another storage location (ADR 0013).</summary>
public sealed class HomeMoveCopierTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("tidhold-move-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Source => Path.Combine(directory.FullName, "source");

    private string Staging => Path.Combine(directory.FullName, "staging");

    [Fact]
    public async Task Copy_WhenTheSourceHasFilesAndFolders_CopiesThemWithTheSameContent()
    {
        Write("a.txt", "first");
        Write("Photos/2026/b.jpg", new string('x', 100_000));
        Directory.CreateDirectory(Path.Combine(Source, "Empty"));
        var copier = Copier();

        var total = await HomeMoveCopier.MeasureAsync(Source, Token);
        await copier.CopyAsync(Source, Staging, _ => { }, Token);

        total.Should().Be(100_005);
        Tree(Staging).Should().Equal(Tree(Source));
        Directory.Exists(Path.Combine(Staging, "Empty")).Should().BeTrue();
        Directory.GetFiles(Staging, "*.tidhold-part", SearchOption.AllDirectories).Should().BeEmpty();
    }

    [Fact]
    public async Task Copy_WhenANameEndsLikeAPartialCopy_KeepsEveryEntry()
    {
        Write("z", "file");
        Write("z.tidhold-part/inside.txt", "folder");
        Write("y", "first");
        Write("y.tidhold-part", "second");

        await Copier().CopyAsync(Source, Staging, _ => { }, Token);

        Tree(Staging).Should().Equal(Tree(Source));
    }

    [Fact]
    public async Task Copy_WhenTheSourceChangesDuringTheFirstPass_CopiesTheChangesAgain()
    {
        Write("kept.txt", "kept");
        Write("changed.txt", "before");
        Write("removed.txt", "gone soon");
        var changed = false;

        await Copier().CopyAsync(Source, Staging, _ =>
        {
            if (changed)
            {
                return;
            }

            changed = true;
            Write("changed.txt", "after, longer");
            Write("added/new.txt", "new");
            File.Delete(Path.Combine(Source, "removed.txt"));
        }, Token);

        Tree(Staging).Should().Equal(Tree(Source));
    }

    [Fact]
    public async Task Copy_WhenTheSourceKeepsChanging_FailsAfterTheLastPass()
    {
        Write("busy.txt", "0");
        var counter = 0;

        var copy = () => Copier(maximumPasses: 2).CopyAsync(Source, Staging, _ => Write("busy.txt", new string('x', ++counter)), Token);

        (await copy.Should().ThrowAsync<HomeMoveException>()).Which.Message.Should().Contain("busy.txt");
    }

    [Fact]
    public async Task Measure_WhenTheSourceContainsALink_FailsAndNamesIt()
    {
        Write("a.txt", "a");
        var outside = Directory.CreateDirectory(Path.Combine(directory.FullName, "outside")).FullName;
        var link = Path.Combine(Source, "escape");
        await DirectoryLink.CreateAsync(link, outside, Token);

        try
        {
            var measure = () => HomeMoveCopier.MeasureAsync(Source, Token);

            (await measure.Should().ThrowAsync<HomeMoveException>()).Which.Message.Should().Contain("escape");
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    [Fact]
    public async Task Copy_WhenCancelled_StopsWithoutFinishingTheCopy()
    {
        Write("a.txt", "a");
        Write("b.txt", "b");
        using var cancel = new CancellationTokenSource();

        var copy = () => Copier().CopyAsync(Source, Staging, _ => cancel.Cancel(), cancel.Token);

        await copy.Should().ThrowAsync<OperationCanceledException>();
    }

    public void Dispose() => directory.Delete(recursive: true);

    private static HomeMoveCopier Copier(int maximumPasses = 3) =>
        new(Options.Create(new HomeMovesOptions { MaximumPasses = maximumPasses, CopyBufferBytes = 4096 }));

    private static string[] Tree(string root) =>
        Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories)
            .Select(path => (Name: Path.GetRelativePath(root, path).Replace('\\', '/'), Path: path))
            .Select(entry => File.Exists(entry.Path) ? $"{entry.Name}={File.ReadAllText(entry.Path)}" : $"{entry.Name}/")
            .Order(StringComparer.Ordinal)
            .ToArray();

    private void Write(string name, string content)
    {
        var path = Path.Combine([Source, .. name.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? Source);
        File.WriteAllText(path, content);
    }
}
