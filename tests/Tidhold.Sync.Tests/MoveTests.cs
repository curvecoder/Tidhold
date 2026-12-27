using AwesomeAssertions;
using Tidhold.Sync.Local;

namespace Tidhold.Sync.Tests;

/// <summary>A rename is sent as one: sent as a deletion, it would destroy versions, shares and links on the server.</summary>
public sealed class MoveTests
{
    [Fact]
    public async Task Round_WhenAFileIsRenamed_MovesItOnTheServer()
    {
        using var fixture = await WithAsync("a.txt", "b.txt");

        File.Move(fixture.PathOf("a.txt"), fixture.PathOf("c.txt"));
        await fixture.RunAsync();
        await fixture.RunAsync();

        fixture.Server.Moved.Should().Equal("c.txt");
        fixture.Server.Entries.Keys.Should().Equal("b.txt", "c.txt");
        fixture.Server.Kept.Should().BeEmpty("nothing was deleted");
        (await fixture.RunAsync()).Done.Should().Be(0, "both sides agree");
    }

    [Fact]
    public async Task Round_WhenAFolderIsRenamedIntoANewOne_MovesItWhole()
    {
        using var fixture = await WithAsync("f/a.txt", "f/g/b.txt", "f/g/empty/x");
        Directory.CreateDirectory(fixture.PathOf("new"));

        Directory.Move(fixture.PathOf("f"), fixture.PathOf("new/F"));
        await fixture.RunAsync();

        fixture.Server.Moved.Should().Contain("new/F").And.Contain("new/F/g/b.txt");
        fixture.Server.Entries.Keys.Should().NotContain(path => path.StartsWith("f", StringComparison.Ordinal));
        fixture.Server.Kept.Should().BeEmpty();
        (await fixture.RunAsync()).Done.Should().Be(0);
    }

    [Fact]
    public async Task Round_WhenOnlyTheCaseChanges_MovesIt()
    {
        using var fixture = await WithAsync("Photo.txt");

        File.Move(fixture.PathOf("Photo.txt"), fixture.PathOf("photo.txt"));
        await fixture.RunAsync();

        fixture.Server.Entries.Keys.Should().Equal("photo.txt");
        (await fixture.RunAsync()).Done.Should().Be(0);
    }

    [Fact]
    public async Task Round_WhenOnlyTheCaseChangesOfAFileEditedOnTheServer_ReportsTheVersionItCannotTake()
    {
        using var fixture = new EngineFixture(new LocalNames(IsWindows: true, []));
        fixture.Write("Photo.txt", "first");
        await fixture.RunAsync();
        File.Move(fixture.PathOf("Photo.txt"), fixture.PathOf("photo.txt"));
        fixture.Server.Put("Photo.txt", "edited there");

        await fixture.RunAsync();
        var result = await fixture.RunAsync();

        fixture.Server.Entries["Photo.txt"].Content.Should().Be("edited there");
        result.Problems.Should().ContainSingle();
    }

    [Fact]
    public async Task Round_WhenTheRenamedFolderChangedOnTheServer_KeepsTheNewFile()
    {
        using var fixture = await WithAsync("f/a.txt");
        Directory.Move(fixture.PathOf("f"), fixture.PathOf("g"));
        fixture.Server.Put("f/new.txt", "new");

        await fixture.RunAsync();
        await fixture.RunAsync();
        await fixture.RunAsync();

        fixture.Read().Keys.Should().Contain("g/a.txt").And.Contain("f/new.txt");
        fixture.Server.Entries.Keys.Should().Contain("g/a.txt").And.Contain("f/new.txt");
    }

    [Fact]
    public async Task Round_WhenAFileIsCopiedThenDeleted_ChoosesNoTargetAtRandom()
    {
        using var fixture = await WithAsync("a.txt");
        File.Copy(fixture.PathOf("a.txt"), fixture.PathOf("b.txt"));
        File.Copy(fixture.PathOf("a.txt"), fixture.PathOf("c.txt"));
        File.Delete(fixture.PathOf("a.txt"));

        await fixture.RunAsync();

        fixture.Server.Moved.Should().BeEmpty();
        fixture.Server.Entries.Keys.Should().Equal("b.txt", "c.txt");
    }

    [Fact]
    public async Task Round_WhenABigFolderIsRenamed_AsksForNoAgreement()
    {
        using var fixture = await WithAsync([.. Enumerable.Range(0, 30).Select(number => $"f/{number}.txt")]);

        Directory.Move(fixture.PathOf("f"), fixture.PathOf("g"));
        var result = await fixture.RunAsync();

        result.NeedsAgreement.Should().Be(0);
        fixture.Server.Entries.Should().ContainKey("g/29.txt");
    }

    [Fact]
    public async Task Round_WhenANewFileOnlyLooksLikeTheDeletedOne_SendsItsContent()
    {
        using var fixture = await WithAsync("a.txt", "z.txt");
        var date = File.GetLastWriteTimeUtc(fixture.PathOf("a.txt"));
        File.Delete(fixture.PathOf("a.txt"));
        fixture.Write("b.txt", "CONTENT OF A.TXT");
        File.SetLastWriteTimeUtc(fixture.PathOf("b.txt"), date);

        await fixture.RunAsync();
        await fixture.RunAsync();

        fixture.Server.Entries.Keys.Should().Equal("b.txt", "z.txt");
        fixture.Server.Entries["b.txt"].Content.Should().Be("CONTENT OF A.TXT");
    }

    [Fact]
    public async Task Round_WhenANewFolderOnlyLooksLikeTheDeletedOne_SendsWhatItHolds()
    {
        using var fixture = await WithAsync("f/longer.txt", "f/b.txt", "z.txt");
        var date = File.GetLastWriteTimeUtc(fixture.PathOf("f/b.txt"));
        Directory.Move(fixture.PathOf("f"), fixture.PathOf("g"));
        fixture.Write("g/b.txt", "CONTENT OF F/B.TXT");
        File.SetLastWriteTimeUtc(fixture.PathOf("g/b.txt"), date);

        for (var round = 0; round < 4; round++)
        {
            await fixture.RunAsync();
        }

        fixture.Server.Entries.Keys.Should().Equal("g", "g/b.txt", "g/longer.txt", "z.txt");
        fixture.Server.Entries["g/b.txt"].Content.Should().Be("CONTENT OF F/B.TXT");
        fixture.Server.Moved.Should().Contain("g/longer.txt", "that file is the same");
    }

    private static async Task<EngineFixture> WithAsync(params string[] paths)
    {
        var fixture = new EngineFixture();
        foreach (var path in paths)
        {
            fixture.Write(path, "content of " + path);
        }

        await fixture.RunAsync();
        await fixture.RunAsync();
        fixture.Server.Kept.Clear();
        return fixture;
    }
}
