using System.Net;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

/// <summary>Creating shares, giving and taking back rights, and the lists of shares (ADR 0009).</summary>
public sealed class ShareManagementTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Incoming_WhenSharedDirectlyAndThroughAGroup_ShowsTheShareOnceWithTheHighestRight()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var family = await factory.CreateGroupAsync("Family", ana.UserId, bob.UserId);
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();
        (await ana.GrantAsync(share, "group", family, "write")).Dispose();

        var incoming = await bob.GetJsonAsync("/api/shares/incoming");

        incoming.GetArrayLength().Should().Be(1);
        incoming[0].GetProperty("id").GetGuid().Should().Be(share);
        incoming[0].GetProperty("name").GetString().Should().Be("Holidays");
        incoming[0].GetProperty("ownerName").GetString().Should().Be("ana");
        incoming[0].GetProperty("right").GetString().Should().Be("write");
    }

    [Fact]
    public async Task Owned_WhenGrantsExist_ListsThemWithTheirNames()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var family = await factory.CreateGroupAsync("Family", ana.UserId);
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();
        (await ana.GrantAsync(share, "group", family, "manage")).Dispose();

        var owned = await ana.GetJsonAsync("/api/shares");

        var grants = owned[0].GetProperty("grants").EnumerateArray()
            .Select(grant => $"{grant.GetProperty("kind").GetString()}:{grant.GetProperty("name").GetString()}:{grant.GetProperty("right").GetString()}");
        grants.Should().BeEquivalentTo("user:bob:read", "group:Family:manage");
    }

    // Thousands of deletions sent by a computer hold the home one after the other. Opening the panel again must not queue.
    [Fact]
    public async Task Create_WhenAlreadySharedAndTheHomeIsHeld_AnswersWithoutWaiting()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        using var held = await factory.Services.GetRequiredService<FileReplaceGate>().EnterAsync(ana.UserId, "/", Token);

        using var response = await ana.Api.PostAsync("/api/shares", new { path = "Holidays" }, Token).WaitAsync(TimeSpan.FromSeconds(10), Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.ReadJsonAsync(Token)).GetProperty("id").GetGuid().Should().Be(share);
    }

    [Fact]
    public async Task Grant_WhenGivenAgain_ReplacesTheRight()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");

        (await ana.GrantAsync(share, "user", bob.UserId, "write")).Dispose();
        using var response = await ana.GrantAsync(share, "user", bob.UserId, "read");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await bob.GetJsonAsync("/api/shares/incoming"))[0].GetProperty("right").GetString().Should().Be("read");
    }

    [Fact]
    public async Task Grant_WhenAManagerAddsSomeone_LetsThemIn()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var cid = await ShareTestSession.SignInAsync(factory, "cid");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "manage")).Dispose();

        using var response = await bob.GrantAsync(share, "user", cid.UserId, "read");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await cid.NamesAsync(string.Empty, share)).Should().BeEmpty();
    }

    [Fact]
    public async Task Grant_WhenTheCallerOnlyWrites_Answers403()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var cid = await ShareTestSession.SignInAsync(factory, "cid");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "write")).Dispose();

        using var response = await bob.GrantAsync(share, "user", cid.UserId, "read");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("user", "self")]
    [InlineData("user", "unknown")]
    [InlineData("group", "unknown")]
    [InlineData("robot", "unknown")]
    public async Task Grant_WhenTheGranteeIsNotValid_RefusesIt(string kind, string who)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");

        using var response = await ana.GrantAsync(share, kind, string.Equals(who, "self", StringComparison.Ordinal) ? ana.UserId : Guid.NewGuid(), "read");

        response.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Grant_WhenTheRightIsUnknown_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");

        using var response = await ana.GrantAsync(share, "user", bob.UserId, "own");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task RevokeGrant_WhenTheOwnerRemovesIt_ClosesTheShareToTheGrantee()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();

        using var revoke = await ana.Api.DeleteAsync($"/api/shares/{share}/grants/user/{bob.UserId}", Token);
        using var list = await bob.ListAsync(string.Empty, share);

        revoke.StatusCode.Should().Be(HttpStatusCode.NoContent);
        list.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteShare_WhenAManagerTries_Answers403AndOnlyTheOwnerMay()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "manage")).Dispose();

        using var byManager = await bob.Api.DeleteAsync($"/api/shares/{share}", Token);
        using var byOwner = await ana.Api.DeleteAsync($"/api/shares/{share}", Token);

        byManager.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        byOwner.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ana.NamesAsync(string.Empty)).Should().Equal("Holidays");
    }

    [Theory]
    [InlineData("", HttpStatusCode.Conflict)]
    [InlineData("Missing", HttpStatusCode.NotFound)]
    [InlineData("missing.txt", HttpStatusCode.NotFound)]
    [InlineData("../x", HttpStatusCode.BadRequest)]
    public async Task CreateShare_WhenThePathNamesNothingBelowTheHome_RefusesIt(string path, HttpStatusCode expected)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("a.txt")).Dispose();

        using var response = await ana.Api.PostAsync("/api/shares", new { path }, Token);

        response.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task CreateShare_WhenTheFolderIsSharedAlready_ReturnsTheSameShare()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");

        var first = await ana.ShareAsync("Holidays");
        using var again = await ana.Api.PostAsync("/api/shares", new { path = "Holidays" }, Token);

        again.StatusCode.Should().Be(HttpStatusCode.OK);
        (await again.ReadJsonAsync(Token)).GetProperty("id").GetGuid().Should().Be(first);
    }

    [Fact]
    public async Task ShareDetails_WhenTheCallerOnlyReads_Answers403()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();

        using var asReader = await bob.Api.Client.GetAsync(new Uri($"/api/shares/{share}", UriKind.Relative), Token);
        var asOwner = await ana.GetJsonAsync($"/api/shares/{share}");

        asReader.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        asOwner.GetProperty("grants").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Grant_WhenAManagerTargetsThemselves_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var family = await factory.CreateGroupAsync("Family", ana.UserId, bob.UserId);
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "group", family, "manage")).Dispose();

        using var response = await bob.GrantAsync(share, "user", bob.UserId, "manage");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Grant_WhenAManagerChangesAnotherManager_Answers403AndOnlyTheOwnerMay()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var cid = await ShareTestSession.SignInAsync(factory, "cid");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "manage")).Dispose();
        (await ana.GrantAsync(share, "user", cid.UserId, "manage")).Dispose();

        using var lower = await bob.GrantAsync(share, "user", cid.UserId, "read");
        using var revoke = await bob.Api.DeleteAsync($"/api/shares/{share}/grants/user/{cid.UserId}", Token);
        using var byOwner = await ana.GrantAsync(share, "user", cid.UserId, "read");

        lower.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        revoke.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        byOwner.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task ShareDetails_WhenTheCallerIsAManager_LeavesOutTheOwnersPath()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Private");
        await ana.CreateFolderAsync("Private/Holidays");
        var share = await ana.ShareAsync("Private/Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "manage")).Dispose();

        var asManager = await bob.GetJsonAsync($"/api/shares/{share}");
        var asOwner = await ana.GetJsonAsync($"/api/shares/{share}");

        asManager.GetProperty("path").GetString().Should().Be("Holidays");
        asOwner.GetProperty("path").GetString().Should().Be("Private/Holidays");
    }

    [Fact]
    public async Task Grant_WhenTheAccountIsDisabled_AnswersLikeAnActiveOne()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var gone = await factory.CreateUserAsync("gone");
        await factory.DisableAsync(gone);
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");

        using var response = await ana.GrantAsync(share, "user", gone, "read");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Grant_WhenTheCallerIsNotInTheGroup_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var others = await factory.CreateGroupAsync("Others");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");

        using var response = await ana.GrantAsync(share, "group", others, "read");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Grant_WhenTheShareWasDeleted_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.Api.DeleteAsync($"/api/shares/{share}", Token)).Dispose();

        using var response = await ana.GrantAsync(share, "user", bob.UserId, "read");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

}
