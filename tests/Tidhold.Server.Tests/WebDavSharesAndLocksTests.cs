using System.Net;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Data;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>Shared folders under /dav-shares/ and the locks WebDAV clients take (ADR 0029).</summary>
public sealed class WebDavSharesAndLocksTests
{
    private const string SharedFolder = "/dav-shares/Photos%20(ana)";

    // Links escape the parentheses that a request may send as they are.
    private const string SharedHref = "/dav-shares/Photos%20%28ana%29";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Propfind_OfTheSharesRoot_ListsTheFoldersSharedWithTheUser()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ShareWithAsync(ana, bob, "read");
        using var client = await DeviceAsync(factory, bob, "bob", "Laptop");

        using var response = await client.SendAsync(Propfind("/dav-shares/", "1"), Token);
        var responses = await MultistatusAsync(response);

        response.StatusCode.Should().Be((HttpStatusCode)207);
        responses.Select(entry => entry.Href).Should().Equal("/dav-shares/", SharedHref + "/");
        responses.Should().OnlyContain(entry => entry.IsCollection);
    }

    [Fact]
    public async Task Propfind_OfAShare_DoesNotTellTheStorageOfItsOwner()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ShareWithAsync(ana, bob, "read");
        using var client = await DeviceAsync(factory, bob, "bob", "Laptop");

        using var response = await client.SendAsync(Propfind(SharedFolder + "/", "0"), Token);

        response.StatusCode.Should().Be((HttpStatusCode)207);
        (await response.Content.ReadAsStringAsync(Token)).Should().NotContain("quota-");
    }

    [Fact]
    public async Task Get_OfAFileInAShare_ReturnsItsContent()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ShareWithAsync(ana, bob, "read");
        (await ana.UploadAsync("Photos/a.txt")).Dispose();
        using var client = await DeviceAsync(factory, bob, "bob", "Laptop");

        using var listing = await client.SendAsync(Propfind(SharedFolder + "/", "1"), Token);
        using var response = await client.GetAsync(SharedFolder + "/a.txt", Token);

        (await MultistatusAsync(listing)).Select(entry => entry.Href).Should().Equal(SharedHref + "/", SharedHref + "/a.txt");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsByteArrayAsync(Token)).Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task Get_WhenAShareIsNamedInTheQuery_StaysInTheHome()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ShareWithAsync(ana, bob, "read");
        using var client = await DeviceAsync(factory, bob, "bob", "Laptop");
        using var scope = factory.Services.CreateScope();
        var share = scope.ServiceProvider.GetRequiredService<TidholdDbContext>().Shares.Single().Id;

        using var response = await client.GetAsync($"/dav/a.txt?share={share}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound, "the shares are under their own address");
    }

    [Fact]
    public async Task Put_InAReadOnlyShare_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ShareWithAsync(ana, bob, "read");
        using var client = await DeviceAsync(factory, bob, "bob", "Laptop");

        using var response = await client.SendAsync(Put(SharedFolder + "/b.txt", [4]), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ana.NamesAsync("Photos")).Should().BeEmpty();
    }

    [Fact]
    public async Task Put_InAWritableShare_StoresTheFileInTheOwnersFolder()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ShareWithAsync(ana, bob, "write");
        using var client = await DeviceAsync(factory, bob, "bob", "Laptop");

        using var response = await client.SendAsync(Put(SharedFolder + "/b.txt", [4]), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await ana.NamesAsync("Photos")).Should().Equal("b.txt");
    }

    [Fact]
    public async Task Propfind_OfAFolderThatIsNotSharedWithTheUser_Returns404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Photos");
        await ana.ShareAsync("Photos");
        using var client = await DeviceAsync(factory, bob, "bob", "Laptop");

        using var response = await client.SendAsync(Propfind(SharedFolder + "/", "0"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Move_FromAShareToTheHome_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ShareWithAsync(ana, bob, "write");
        (await ana.UploadAsync("Photos/a.txt")).Dispose();
        using var client = await DeviceAsync(factory, bob, "bob", "Laptop");

        using var response = await client.SendAsync(Transfer("MOVE", SharedFolder + "/a.txt", "/dav/a.txt", overwrite: null), Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        (await ana.NamesAsync("Photos")).Should().Equal("a.txt");
    }

    [Fact]
    public async Task Put_WhenAnotherDeviceHoldsTheLock_Returns423()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("a.txt")).Dispose();
        using var laptop = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var phone = await DeviceAsync(factory, ana, "ana", "Phone");
        using var locked = await laptop.SendAsync(Lock("/dav/a.txt"), Token);

        using var response = await phone.SendAsync(Put("/dav/a.txt", [9]), Token);

        locked.StatusCode.Should().Be(HttpStatusCode.OK);
        response.StatusCode.Should().Be(HttpStatusCode.Locked);
        (await (await ana.DownloadAsync("a.txt")).Content.ReadAsByteArrayAsync(Token)).Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task Put_WithTheLockToken_ReplacesTheFile()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("a.txt")).Dispose();
        using var laptop = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var locked = await laptop.SendAsync(Lock("/dav/a.txt"), Token);

        using var response = await laptop.SendAsync(Put("/dav/a.txt", [9], LockTokenOf(locked)), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Upload_WhenAWebDavClientHoldsTheLock_Returns423()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("a.txt")).Dispose();
        using var laptop = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var locked = await laptop.SendAsync(Lock("/dav/a.txt"), Token);

        using var replace = await ana.Api.SendContentAsync(HttpMethod.Put, "/api/files/content?path=a.txt&overwrite=true", new ByteArrayContent([9]), Token);
        using var delete = await ana.DeleteAsync("a.txt");

        replace.StatusCode.Should().Be(HttpStatusCode.Locked);
        delete.StatusCode.Should().Be(HttpStatusCode.Locked);
    }

    [Fact]
    public async Task Lock_WhenAnotherDeviceHoldsTheLock_Returns423()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var laptop = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var phone = await DeviceAsync(factory, ana, "ana", "Phone");
        using var first = await laptop.SendAsync(Lock("/dav/a.txt"), Token);

        using var second = await phone.SendAsync(Lock("/dav/a.txt"), Token);

        second.StatusCode.Should().Be(HttpStatusCode.Locked);
    }

    [Fact]
    public async Task Put_FromAnotherDeviceAfterTheUnlock_Succeeds()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("a.txt")).Dispose();
        using var laptop = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var phone = await DeviceAsync(factory, ana, "ana", "Phone");
        using var locked = await laptop.SendAsync(Lock("/dav/a.txt"), Token);
        using var unlock = new HttpRequestMessage(new HttpMethod("UNLOCK"), "/dav/a.txt");
        unlock.Headers.TryAddWithoutValidation("Lock-Token", LockTokenOf(locked));
        using var unlocked = await laptop.SendAsync(unlock, Token);

        using var response = await phone.SendAsync(Put("/dav/a.txt", [9]), Token);

        unlocked.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Unlock_WithAnotherUsersToken_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ShareWithAsync(ana, bob, "write");
        (await ana.UploadAsync("Photos/a.txt")).Dispose();
        using var anaClient = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var bobClient = await DeviceAsync(factory, bob, "bob", "Laptop");
        using var locked = await anaClient.SendAsync(Lock("/dav/Photos/a.txt"), Token);
        using var unlock = new HttpRequestMessage(new HttpMethod("UNLOCK"), SharedFolder + "/a.txt");
        unlock.Headers.TryAddWithoutValidation("Lock-Token", LockTokenOf(locked));

        using var unlocked = await bobClient.SendAsync(unlock, Token);
        using var put = await bobClient.SendAsync(Put(SharedFolder + "/a.txt", [9], LockTokenOf(locked)), Token);

        unlocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        put.StatusCode.Should().Be(HttpStatusCode.Locked);
    }

    [Fact]
    public async Task Put_WhenTheLockHasExpired_Succeeds()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new TidholdServerFactory(configureServices: services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("a.txt")).Dispose();
        using var laptop = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var phone = await DeviceAsync(factory, ana, "ana", "Phone");
        using var locked = await laptop.SendAsync(Lock("/dav/a.txt"), Token);
        clock.Advance(TimeSpan.FromHours(2));

        using var response = await phone.SendAsync(Put("/dav/a.txt", [9]), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Put_InsideAFolderLockedWithInfiniteDepth_Returns423()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Work");
        using var laptop = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var phone = await DeviceAsync(factory, ana, "ana", "Phone");
        using var locked = await laptop.SendAsync(Lock("/dav/Work", "infinity"), Token);

        using var response = await phone.SendAsync(Put("/dav/Work/new.txt", [9]), Token);

        locked.StatusCode.Should().Be(HttpStatusCode.OK);
        response.StatusCode.Should().Be(HttpStatusCode.Locked);
    }

    [Fact]
    public async Task Delete_OfAFolderHoldingALockedFile_Returns423()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Work");
        (await ana.UploadAsync("Work/a.txt")).Dispose();
        using var laptop = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var phone = await DeviceAsync(factory, ana, "ana", "Phone");
        using var locked = await laptop.SendAsync(Lock("/dav/Work/a.txt"), Token);

        using var response = await phone.DeleteAsync("/dav/Work", Token);

        response.StatusCode.Should().Be(HttpStatusCode.Locked);
        (await ana.NamesAsync("Work")).Should().Equal("a.txt");
    }

    [Fact]
    public async Task Lock_WhenRefreshedWithItsToken_KeepsTheSameToken()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var laptop = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var locked = await laptop.SendAsync(Lock("/dav/a.txt"), Token);
        using var refresh = new HttpRequestMessage(new HttpMethod("LOCK"), "/dav/a.txt");
        refresh.Headers.TryAddWithoutValidation("If", $"({LockTokenOf(locked)})");

        using var refreshed = await laptop.SendAsync(refresh, Token);

        refreshed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await refreshed.Content.ReadAsStringAsync(Token)).Should().Contain(LockTokenOf(locked).Trim('<', '>'));
    }

    [Fact]
    public async Task Lock_WhenTheAccountHoldsTheMostLocks_IsRefused()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Dav:MaximumLocksPerAccount"] = "1" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var laptop = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var first = await laptop.SendAsync(Lock("/dav/a.txt"), Token);

        using var second = await laptop.SendAsync(Lock("/dav/b.txt"), Token);

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task RestoreFromTrash_WhenAnotherFileOfTheHomeIsLocked_Succeeds()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("a.txt")).Dispose();
        (await ana.UploadAsync("b.txt")).Dispose();
        using var laptop = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var locked = await laptop.SendAsync(Lock("/dav/a.txt"), Token);
        (await ana.DeleteAsync("b.txt")).Dispose();
        var trash = await ana.GetJsonAsync("/api/trash");
        var id = trash.GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid();

        using var restore = await ana.Api.PostAsync($"/api/trash/{id}/restore", null, Token);

        restore.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Share_OfAFolderHoldingALockedFile_Succeeds()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Photos");
        (await ana.UploadAsync("Photos/a.txt")).Dispose();
        using var laptop = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var locked = await laptop.SendAsync(Lock("/dav/Photos/a.txt"), Token);

        var share = await ana.ShareAsync("Photos");

        share.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Unlock_ByTheOwnerOfTheFile_ReleasesTheLockOfAGrantee()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ShareWithAsync(ana, bob, "write");
        (await ana.UploadAsync("Photos/a.txt")).Dispose();
        using var anaClient = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var bobClient = await DeviceAsync(factory, bob, "bob", "Laptop");
        using var locked = await bobClient.SendAsync(Lock(SharedFolder + "/a.txt"), Token);
        using var unlock = new HttpRequestMessage(new HttpMethod("UNLOCK"), "/dav/Photos/a.txt");
        unlock.Headers.TryAddWithoutValidation("Lock-Token", LockTokenOf(locked));

        using var unlocked = await anaClient.SendAsync(unlock, Token);
        using var put = await anaClient.SendAsync(Put("/dav/Photos/a.txt", [9]), Token);

        unlocked.StatusCode.Should().Be(HttpStatusCode.NoContent);
        put.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task PutByTheOwner_AfterTheGrantIsRevoked_Succeeds()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Photos");
        var share = await ana.ShareAsync("Photos");
        (await ana.GrantAsync(share, "user", bob.UserId, "write")).Dispose();
        (await ana.UploadAsync("Photos/a.txt")).Dispose();
        using var bobClient = await DeviceAsync(factory, bob, "bob", "Laptop");
        using var locked = await bobClient.SendAsync(Lock(SharedFolder + "/a.txt"), Token);
        using var revoked = await ana.Api.DeleteAsync($"/api/shares/{share}/grants/user/{bob.UserId}", Token);
        using var anaClient = await DeviceAsync(factory, ana, "ana", "Laptop");

        using var put = await anaClient.SendAsync(Put("/dav/Photos/a.txt", [9]), Token);

        locked.StatusCode.Should().Be(HttpStatusCode.OK);
        revoked.StatusCode.Should().Be(HttpStatusCode.NoContent);
        put.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task PutByTheOwner_AfterTheHolderLeftTheGroup_Succeeds()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var group = await factory.CreateGroupAsync("Readers", ana.UserId, bob.UserId);
        await ana.CreateFolderAsync("Photos");
        var share = await ana.ShareAsync("Photos");
        (await ana.GrantAsync(share, "group", group, "write")).Dispose();
        (await ana.UploadAsync("Photos/a.txt")).Dispose();
        using var bobClient = await DeviceAsync(factory, bob, "bob", "Laptop");
        using var locked = await bobClient.SendAsync(Lock(SharedFolder + "/a.txt"), Token);
        using var removed = await administrator.DeleteAsync($"/api/admin/groups/{group}/members/{bob.UserId}", Token);
        using var anaClient = await DeviceAsync(factory, ana, "ana", "Laptop");

        using var put = await anaClient.SendAsync(Put("/dav/Photos/a.txt", [9]), Token);

        locked.StatusCode.Should().Be(HttpStatusCode.OK);
        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        put.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Delete_OfTheShare_ReleasesTheLocksOfItsGrantees()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Photos");
        var share = await ana.ShareAsync("Photos");
        (await ana.GrantAsync(share, "user", bob.UserId, "write")).Dispose();
        (await ana.UploadAsync("Photos/a.txt")).Dispose();
        using var bobClient = await DeviceAsync(factory, bob, "bob", "Laptop");
        using var locked = await bobClient.SendAsync(Lock(SharedFolder + "/a.txt"), Token);
        using var deleted = await ana.Api.DeleteAsync($"/api/shares/{share}", Token);

        using var replace = await ana.Api.SendContentAsync(HttpMethod.Put, "/api/files/content?path=Photos/a.txt&overwrite=true", new ByteArrayContent([9]), Token);

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        replace.IsSuccessStatusCode.Should().BeTrue();
    }

    private static async Task ShareWithAsync(ShareTestSession owner, ShareTestSession grantee, string right)
    {
        await owner.CreateFolderAsync("Photos");
        var share = await owner.ShareAsync("Photos");
        using var granted = await owner.GrantAsync(share, "user", grantee.UserId, right);
        granted.IsSuccessStatusCode.Should().BeTrue();
    }
}
