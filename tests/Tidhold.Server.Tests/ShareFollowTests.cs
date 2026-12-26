using System.Net;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>Shares follow their folder when it is renamed, moved or deleted, through any space (ADR 0009).</summary>
public sealed class ShareFollowTests
{
    [Fact]
    public async Task Move_WhenTheOwnerRenamesTheSharedFolder_KeepsTheShareWorking()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        (await ana.UploadAsync("Holidays/beach.jpg")).Dispose();
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();

        (await ana.MoveAsync("Holidays", "Holidays 2026")).Dispose();

        (await bob.NamesAsync(string.Empty, share)).Should().Equal("beach.jpg");
    }

    [Fact]
    public async Task Move_WhenTheFolderIsSharedAgainMeanwhile_LeavesOneShareOnTheMovedFolder()
    {
        // Found by the scan of 0.12.0: a share created between the move on the disk and the one in the database made the
        // second fail. The first share then stayed on the free path, for the next folder of that name to inherit.
        const int rounds = 25;
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        for (var round = 0; round < rounds; round++)
        {
            await ana.CreateFolderAsync($"from{round}");
            await ana.ShareAsync($"from{round}");
            var target = $"to{round}";
            var sharing = Task.WhenAll(Enumerable.Range(0, 3).Select(_ => ShareOnceThereAsync(ana, target)));

            using var move = await ana.MoveAsync($"from{round}", target);
            var answers = await sharing;

            move.StatusCode.Should().Be(HttpStatusCode.OK);
            answers.Should().OnlyContain(status => status == HttpStatusCode.OK || status == HttpStatusCode.Created);
        }

        var shared = (await ana.GetJsonAsync("/api/shares")).EnumerateArray().Select(share => share.GetProperty("path").GetString());
        shared.Should().BeEquivalentTo(Enumerable.Range(0, rounds).Select(round => $"to{round}"));
    }

    private static async Task<HttpStatusCode> ShareOnceThereAsync(ShareTestSession owner, string path)
    {
        while (true)
        {
            using var answer = await owner.Api.PostAsync("/api/shares", new { path }, TestContext.Current.CancellationToken);
            if (answer.StatusCode != HttpStatusCode.NotFound)
            {
                return answer.StatusCode;
            }
        }
    }

    [Fact]
    public async Task Move_WhenOnlyTheCaseOfTheNameChanges_KeepsTheShareWorking()
    {
        // On a file system that ignores case, the target path names the entry being renamed: forgetting what names the
        // target would drop the entry's own share.
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        (await ana.UploadAsync("Holidays/beach.jpg")).Dispose();
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();

        using var move = await ana.MoveAsync("Holidays", "holidays");

        move.StatusCode.Should().Be(HttpStatusCode.OK);
        (await bob.NamesAsync(string.Empty, share)).Should().Equal("beach.jpg");
    }

    [Fact]
    public async Task Move_WhenAGranteeMovesAFolderHoldingAnotherShare_KeepsThatShareWorking()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Family");
        await ana.CreateFolderAsync("Family/Photos");
        await ana.CreateFolderAsync("Family/Archive");
        (await ana.UploadAsync("Family/Photos/cat.jpg")).Dispose();
        var family = await ana.ShareAsync("Family");
        var photos = await ana.ShareAsync("Family/Photos");
        (await ana.GrantAsync(family, "user", bob.UserId, "write")).Dispose();
        (await ana.GrantAsync(photos, "user", bob.UserId, "read")).Dispose();

        using var move = await bob.MoveAsync("Photos", "Archive/Photos", family);

        move.StatusCode.Should().Be(HttpStatusCode.OK);
        (await bob.NamesAsync(string.Empty, photos)).Should().Equal("cat.jpg");
    }

    [Fact]
    public async Task Delete_WhenTheSharedFolderIsDeleted_RemovesTheShare()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();

        (await ana.DeleteAsync("Holidays")).Dispose();
        await ana.CreateFolderAsync("Holidays");

        (await bob.GetJsonAsync("/api/shares/incoming")).GetArrayLength().Should().Be(0);
        using var response = await bob.ListAsync(string.Empty, share);
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Move_WhenAFolderWithASimilarPrefixMoves_LeavesTheOtherShareAlone()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Photo");
        await ana.CreateFolderAsync("Photos");
        await ana.ShareAsync("Photos");

        (await ana.MoveAsync("Photo", "Pictures")).Dispose();

        var owned = await ana.GetJsonAsync("/api/shares");
        owned[0].GetProperty("path").GetString().Should().Be("Photos");
    }

    [Fact]
    public async Task CreateFolder_WhenAShareStillNamesAFolderRemovedOutsideTidhold_KeepsTheNewFolderPrivate()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();

        Directory.Delete(Path.Combine(factory.DataDirectory, "files", "homes", ana.UserId.ToString("N"), "Holidays"));
        await ana.CreateFolderAsync("Holidays");
        using var response = await bob.ListAsync(string.Empty, share);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Move_WhenTheTargetPathIsNamedByAStaleShare_KeepsTheMovedFolderPrivate()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Old");
        await ana.CreateFolderAsync("Private");
        var share = await ana.ShareAsync("Old");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();

        Directory.Delete(Path.Combine(factory.DataDirectory, "files", "homes", ana.UserId.ToString("N"), "Old"));
        (await ana.MoveAsync("Private", "Old")).Dispose();
        using var response = await bob.ListAsync(string.Empty, share);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

}
