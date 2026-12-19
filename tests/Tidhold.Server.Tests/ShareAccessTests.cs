using System.Net;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>File routes inside a share: who may do what, and the share's folder as the root of the space (ADR 0009).</summary>
public sealed class ShareAccessTests
{
    [Fact]
    public async Task Share_WhenGrantedRead_LetsTheGranteeListAndDownloadButNotChangeAnything()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        (await ana.UploadAsync("Holidays/beach.jpg")).Dispose();
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();

        using var download = await bob.DownloadAsync("beach.jpg", share);
        using var upload = await bob.UploadAsync("mine.jpg", share);
        using var delete = await bob.DeleteAsync("beach.jpg", share);

        (await bob.NamesAsync(string.Empty, share)).Should().Equal("beach.jpg");
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        upload.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        delete.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Share_WhenGrantedWriteThroughAGroup_PutsTheMembersUploadInTheOwnersFolder()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var family = await factory.CreateGroupAsync("Family", ana.UserId, bob.UserId);
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "group", family, "write")).Dispose();

        using var upload = await bob.UploadAsync("from-bob.jpg", share);

        upload.StatusCode.Should().Be(HttpStatusCode.Created);
        (await ana.NamesAsync("Holidays")).Should().Equal("from-bob.jpg");
        (await bob.NamesAsync(string.Empty)).Should().BeEmpty();
    }

    [Fact]
    public async Task Share_WhenTheUserHoldsNoGrant_Answers404LikeAnUnknownShare()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var eve = await ShareTestSession.SignInAsync(factory, "eve");
        await ana.CreateFolderAsync("Private");
        var share = await ana.ShareAsync("Private");

        using var granted = await eve.ListAsync(string.Empty, share);
        using var unknown = await eve.ListAsync(string.Empty, Guid.NewGuid());

        granted.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Share_WhenTheOwnerIsDisabled_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();

        await factory.DisableAsync(ana.UserId);
        using var response = await bob.ListAsync(string.Empty, share);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Share_WhenAGranteeTriesToLeaveTheShare_RefusesThePath()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        (await ana.UploadAsync("secret.txt")).Dispose();
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "write")).Dispose();

        using var response = await bob.DownloadAsync("../secret.txt", share);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Share_WhenAGranteeMovesOrDeletesTheSharedFolderItself_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "manage")).Dispose();

        using var delete = await bob.DeleteAsync(string.Empty, share);
        using var move = await bob.MoveAsync(string.Empty, "Elsewhere", share);

        delete.StatusCode.Should().Be(HttpStatusCode.Conflict);
        move.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ana.NamesAsync(string.Empty)).Should().Equal("Holidays");
    }

    [Fact]
    public async Task Listing_InAShare_SaysWhatTheUserMayDo()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "write")).Dispose();

        var asGrantee = await bob.GetJsonAsync($"/api/files/list?path=&share={share}");
        var asOwner = await ana.GetJsonAsync("/api/files/list?path=");

        asGrantee.GetProperty("access").GetString().Should().Be("write");
        asOwner.GetProperty("access").GetString().Should().Be("owner");
    }
}
