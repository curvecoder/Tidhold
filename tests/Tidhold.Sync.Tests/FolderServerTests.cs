using AwesomeAssertions;
using Tidhold.Sync.Remote;

namespace Tidhold.Sync.Tests;

/// <summary>A folder of the computer that goes with one folder of the server (ADR 0061).</summary>
public sealed class FolderServerTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Round_WhenTheLinkIsOnOneFolder_ExchangesOnlyWhatThatFolderHolds(bool isExact)
    {
        using var engine = new EngineFixture(remoteFolder: "Photos");
        engine.Server.IsExact = isExact;
        engine.Server.Put("Photos/a.txt", "from the server");
        engine.Server.Put("Photos 2/b.txt", "another folder");
        engine.Server.Put("c.txt", "at the top");
        engine.Write("sub/d.txt", "from the computer");

        await engine.RunAsync();
        engine.Write("a.txt", "changed here, and longer");
        File.Delete(engine.PathOf("sub/d.txt"));
        await engine.RunAsync();
        var last = await engine.RunAsync();

        engine.Read().Should().BeEquivalentTo(new Dictionary<string, string>(StringComparer.Ordinal) { ["a.txt"] = "changed here, and longer" });
        Files(engine.Server).Should().BeEquivalentTo("Photos/a.txt=changed here, and longer", "Photos 2/b.txt=another folder", "c.txt=at the top");
        last.Should().BeEquivalentTo(new { Done = 0, NeedsAgreement = 0 });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Round_WhenTheFolderWasRenamedOnTheServer_StopsAndDeletesNothing(bool isExact)
    {
        using var engine = new EngineFixture(remoteFolder: "Photos");
        engine.Server.IsExact = isExact;
        engine.Server.Put("Photos/a.txt", "one");
        await engine.RunAsync();
        engine.Server.Entries.Remove("Photos/a.txt");
        engine.Server.Entries.Remove("Photos");
        engine.Server.Put("Pictures/a.txt", "one");
        engine.Server.Journal.AddRange(["Photos", "Pictures"]);

        var round = () => engine.RunAsync(mayDeleteMany: true);

        (await round.Should().ThrowAsync<ServerUnavailableException>()).Which.Problem.Should().Be(ServerProblem.FolderGone);
        engine.Read().Should().ContainKey("a.txt");
        Files(engine.Server).Should().Equal("Pictures/a.txt=one");
    }

    [Fact]
    public async Task Round_WhenAFolderAboveWasRenamed_StopsAndDeletesNothing()
    {
        using var engine = new EngineFixture(remoteFolder: "Private/Photos");
        engine.Server.IsExact = true;
        engine.Server.Put("Private/Photos/a.txt", "one");
        await engine.RunAsync();
        engine.Server.Entries.Clear();
        engine.Server.Journal.Add("Private");

        var round = () => engine.RunAsync(mayDeleteMany: true);

        (await round.Should().ThrowAsync<ServerUnavailableException>()).Which.Problem.Should().Be(ServerProblem.FolderGone);
        engine.Read().Should().ContainKey("a.txt");
    }

    [Fact]
    public async Task Round_WhenTheFolderIsBack_GoesOn()
    {
        using var engine = new EngineFixture(remoteFolder: "Photos");
        engine.Server.IsExact = true;
        engine.Server.Put("Photos/a.txt", "one");
        await engine.RunAsync();
        var kept = engine.Server.Entries.ToList();
        engine.Server.Entries.Clear();
        engine.Server.Journal.Add("Photos");
        var gone = () => engine.RunAsync();
        await gone.Should().ThrowAsync<ServerUnavailableException>();

        kept.ForEach(entry => engine.Server.Entries.Add(entry.Key, entry.Value));
        engine.Server.Journal.Add("Photos");
        engine.Write("b.txt", "two");
        await engine.RunAsync();

        Files(engine.Server).Should().BeEquivalentTo("Photos/a.txt=one", "Photos/b.txt=two");
        engine.Read().Should().HaveCount(2);
    }

    [Fact]
    public async Task GiveUpUploads_WhenAnUploadIsInTheFolder_AsksWithThePathOfTheComputer()
    {
        using var engine = new EngineFixture(remoteFolder: "Photos");
        engine.Server.Put("Photos/a.txt", "one");
        await engine.RunAsync();
        await engine.RunAsync();

        engine.Server.IsGivenUp("Photos/gone.txt").Should().BeTrue();
        engine.Server.IsGivenUp("Photos/a.txt").Should().BeFalse();
        engine.Server.IsGivenUp("other/gone.txt").Should().BeFalse();
    }

    [Fact]
    public async Task Round_WhenOnlyOneFileIsFollowed_TouchesNothingElse()
    {
        using var engine = new EngineFixture(remoteFolder: "Keys", files: ["base.kdbx"]);
        engine.Server.Put("Keys/base.kdbx", "first");
        engine.Server.Put("Keys/other.txt", "stays there");
        engine.Write("private.txt", "stays here");
        engine.Write("sub/base.kdbx", "stays here too");

        await engine.RunAsync();
        engine.Write("base.kdbx", "second, and longer");
        await engine.RunAsync();
        engine.Server.Entries.Remove("Keys/base.kdbx");
        engine.Server.Journal.Add("Keys/base.kdbx");
        var asked = await engine.RunAsync();
        await engine.RunAsync(mayDeleteMany: true);

        asked.NeedsAgreement.Should().Be(1, "it is all the link is about");
        engine.Read().Keys.Should().BeEquivalentTo("private.txt", "sub/base.kdbx");
        engine.Read(trash: true).Values.Should().Contain("second, and longer");
        Files(engine.Server).Should().Equal("Keys/other.txt=stays there");
    }

    private static IEnumerable<string> Files(MemoryServer server) => server.Entries.Where(entry => entry.Value.Content is not null).Select(entry => $"{entry.Key}={entry.Value.Content}");
}
