using System.Text.Json;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>The end of a share leaves a line in the activity of its owner and of those who lose access (ADR 0078).</summary>
public sealed class ShareEndActivityTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Stop_WhenAFolderIsShared_TellsTheGranteeAndLeavesAReadLineToTheOwner()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var share = await ShareWithBobAsync(ana, bob);

        (await ana.Api.DeleteAsync($"/api/shares/{share}", Token)).EnsureSuccessStatusCode();

        var told = await NewestAsync(bob);
        Text(told, "kind").Should().Be("share-ended");
        Text(told, "actor").Should().Be("ana");
        Text(told, "target").Should().Be("Plans", "a grantee never learns where the folder sits");
        told.GetProperty("read").GetBoolean().Should().BeFalse();
        var own = await NewestAsync(ana);
        Text(own, "kind").Should().Be("own-share-ended");
        Text(own, "target").Should().Be("Projects/Plans");
        own.GetProperty("read").GetBoolean().Should().BeTrue("the owner knows what they have just done");
    }

    [Fact]
    public async Task Revoke_WhenAPersonIsRemoved_NamesThemToTheOwner()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var share = await ShareWithBobAsync(ana, bob);

        (await ana.Api.DeleteAsync($"/api/shares/{share}/grants/user/{bob.UserId}", Token)).EnsureSuccessStatusCode();

        Text(await NewestAsync(bob), "kind").Should().Be("share-ended");
        var own = await NewestAsync(ana);
        Text(own, "kind").Should().Be("share-person-removed");
        Text(own, "person").Should().Be("bob");
    }

    [Fact]
    public async Task Revoke_WhenAManagerRemovesSomeone_TheOwnerSeesItUnread()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var cid = await ShareTestSession.SignInAsync(factory, "cid");
        var share = await ShareWithBobAsync(ana, bob);
        (await ana.GrantAsync(share, "user", cid.UserId, "manage")).EnsureSuccessStatusCode();

        (await cid.Api.DeleteAsync($"/api/shares/{share}/grants/user/{bob.UserId}", Token)).EnsureSuccessStatusCode();

        var own = await NewestAsync(ana);
        Text(own, "actor").Should().Be("cid");
        own.GetProperty("read").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Revoke_WhenAccessRemainsThroughAGroup_TellsThePersonNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var share = await ShareWithBobAsync(ana, bob);
        var group = await factory.CreateGroupAsync("Family", ana.UserId, bob.UserId);
        (await ana.GrantAsync(share, "group", group, "read")).EnsureSuccessStatusCode();

        (await ana.Api.DeleteAsync($"/api/shares/{share}/grants/user/{bob.UserId}", Token)).EnsureSuccessStatusCode();

        Text(await NewestAsync(bob), "kind").Should().Be("shared");
    }

    [Fact]
    public async Task Delete_WhenAFolderAboveTheSharedOneGoes_TellsBothWhy()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ShareWithBobAsync(ana, bob);

        (await ana.DeleteAsync("Projects")).EnsureSuccessStatusCode();

        var told = await NewestAsync(bob);
        Text(told, "kind").Should().Be("shared-entry-deleted");
        Text(told, "actor").Should().Be("ana");
        var own = await NewestAsync(ana);
        Text(own, "kind").Should().Be("own-shared-entry-deleted");
        Text(own, "target").Should().Be("Projects/Plans");
        own.GetProperty("read").GetBoolean().Should().BeFalse("a synchronised computer may have deleted it, not the owner");
    }

    [Fact]
    public async Task Share_WhenAFileTookThePlaceOfASharedFolder_TellsThatTheFolderIsGone()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ShareWithBobAsync(ana, bob);
        var folder = Directory.EnumerateDirectories(factory.DataDirectory, "Plans", SearchOption.AllDirectories).Single();
        Directory.Delete(folder);
        await File.WriteAllTextAsync(folder, "a file now", Token);

        await ana.ShareAsync("Projects/Plans");

        var told = await NewestAsync(bob);
        Text(told, "kind").Should().Be("shared-entry-deleted");
        Text(told, "actor").Should().BeNull();
    }

    [Fact]
    public async Task DeleteAccount_WhenItSharedAFolder_TellsTheGrantee()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);
        await ShareWithBobAsync(ana, bob);

        (await administrator.DeleteAsync($"/api/admin/users/{ana.UserId}", Token)).EnsureSuccessStatusCode();

        Text(await NewestAsync(bob), "kind").Should().Be("shared-entry-deleted");
    }

    [Fact]
    public async Task Stop_WhenNobodyHadAccess_LeavesNoLine()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Alone");
        var share = await ana.ShareAsync("Alone");

        (await ana.Api.DeleteAsync($"/api/shares/{share}", Token)).EnsureSuccessStatusCode();

        (await ana.GetJsonAsync("/api/activity")).GetProperty("entries").GetArrayLength().Should().Be(0);
    }

    private static async Task<Guid> ShareWithBobAsync(ShareTestSession ana, ShareTestSession bob)
    {
        await ana.CreateFolderAsync("Projects");
        await ana.CreateFolderAsync("Projects/Plans");
        var share = await ana.ShareAsync("Projects/Plans");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).EnsureSuccessStatusCode();
        return share;
    }

    private static async Task<JsonElement> NewestAsync(ShareTestSession session) =>
        (await session.GetJsonAsync("/api/activity")).GetProperty("entries").EnumerateArray().First();

    private static string? Text(JsonElement entry, string name) => entry.GetProperty(name).GetString();
}
