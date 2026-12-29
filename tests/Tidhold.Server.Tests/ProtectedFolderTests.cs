using System.Net;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Files;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>Protected folders: what they hold cannot be changed, whatever the way in, and new files are accepted (ADR 0076).</summary>
public sealed class ProtectedFolderTests
{
    private const string Routes = "/api/protected-folders";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Change_WhenTheFolderIsProtected_IsRefusedFromTheSite()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await PhotosAsync(factory);

        await ShouldBeProtectedAsync(ana.Api.SendContentAsync(HttpMethod.Put, "/api/files/content?path=Photos%2Fa.jpg&overwrite=true", new ByteArrayContent([9]), Token));
        await ShouldBeProtectedAsync(ana.MoveAsync("Photos/a.jpg", "Photos/b.jpg"));
        await ShouldBeProtectedAsync(ana.MoveAsync("Photos/a.jpg", "a.jpg"));
        await ShouldBeProtectedAsync(ana.DeleteAsync("Photos/a.jpg"));
        await ShouldBeProtectedAsync(ana.MoveAsync("Photos", "Pictures"));
        await ShouldBeProtectedAsync(ana.DeleteAsync("Photos"));

        (await ContentAsync(ana)).Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task Change_WhenAFolderAboveIsNamed_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Family");
        await ana.CreateFolderAsync("Family/Photos");
        await ProtectAsync(ana, "Family/Photos");

        await ShouldBeProtectedAsync(ana.DeleteAsync("Family"));
        await ShouldBeProtectedAsync(ana.MoveAsync("Family", "Old"));

        (await ana.NamesAsync("Family")).Should().Equal("Photos");
    }

    [Fact]
    public async Task Change_WhenTheNameOnlyStartsTheSame_IsAccepted()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await PhotosAsync(factory);
        await ana.CreateFolderAsync("Photos to sort");

        using var deleted = await ana.DeleteAsync("Photos to sort");

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Add_WhenTheFolderIsProtected_IsAccepted()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await PhotosAsync(factory);
        (await ana.UploadAsync("new.jpg")).Dispose();

        await ana.CreateFolderAsync("Photos/2026");
        using var uploaded = await ana.UploadAsync("Photos/2026/c.jpg");
        using var moved = await ana.MoveAsync("new.jpg", "Photos/new.jpg");

        uploaded.StatusCode.Should().Be(HttpStatusCode.Created);
        moved.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ana.NamesAsync("Photos")).Should().BeEquivalentTo("2026", "a.jpg", "new.jpg");
        await ShouldBeProtectedAsync(ana.DeleteAsync("Photos/new.jpg"));
    }

    [Fact]
    public async Task Change_WhenItComesThroughWebDav_IsRefusedAndTellsTheOwner()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await PhotosAsync(factory);
        (await ana.UploadAsync("other.jpg")).Dispose();
        using var device = await DeviceAsync(factory, ana, "ana", "Laptop");

        using var put = Put("/dav/Photos/a.jpg", [9]);
        using var overwrittenByMove = Transfer("MOVE", "/dav/other.jpg", "/dav/Photos/a.jpg", overwrite: true);
        using var overwrittenByCopy = Transfer("COPY", "/dav/other.jpg", "/dav/Photos/a.jpg", overwrite: true);
        using var movedOut = Transfer("MOVE", "/dav/Photos/a.jpg", "/dav/other.jpg", overwrite: true);
        await ShouldBeProtectedAsync(device.SendAsync(put, Token));
        await ShouldBeProtectedAsync(device.DeleteAsync("/dav/Photos/a.jpg", Token));
        await ShouldBeProtectedAsync(device.SendAsync(overwrittenByMove, Token));
        await ShouldBeProtectedAsync(device.SendAsync(overwrittenByCopy, Token));
        await ShouldBeProtectedAsync(device.SendAsync(movedOut, Token));

        (await ContentAsync(ana)).Should().Equal(1, 2, 3);
        (await ana.NamesAsync(string.Empty)).Should().Contain("other.jpg", "a refused move leaves its destination");
        var entry = await ActivityAsync(ana);
        entry.GetProperty("kind").GetString().Should().Be("protected-change-refused");
        entry.GetProperty("target").GetString().Should().Be("Photos");
        entry.GetProperty("actor").ValueKind.Should().Be(JsonValueKind.Null, "a device of the owner is not another person");
        entry.GetProperty("count").GetInt32().Should().Be(5);
    }

    [Fact]
    public async Task Change_WhenItComesThroughAShare_IsRefusedAndNamesWhoTried()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await PhotosAsync(factory);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var share = await ana.ShareAsync("Photos");
        (await ana.GrantAsync(share, "user", bob.UserId, "write")).Dispose();

        await ShouldBeProtectedAsync(bob.DeleteAsync("a.jpg", share));
        using var added = await bob.UploadAsync("b.jpg", share);

        added.StatusCode.Should().Be(HttpStatusCode.Created);
        var refused = (await FeedAsync(ana)).Single(entry => string.Equals(entry.GetProperty("kind").GetString(), "protected-change-refused", StringComparison.Ordinal));
        refused.GetProperty("actor").GetString().Should().Be("bob");
    }

    [Fact]
    public async Task Change_WhenItComesInParts_IsRefusedAtTheBeginning()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await PhotosAsync(factory);
        using var device = await DeviceAsync(factory, ana, "ana", "Laptop");

        await ShouldBeProtectedAsync(device.PostAsync("/dav-sync/uploads?path=Photos%2Fa.jpg&size=60", content: null, Token));
    }

    [Fact]
    public async Task Upload_WhenTheFolderIsProtectedMeanwhile_IsRefusedAtTheEnd()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Photos");
        (await ana.UploadAsync("Photos/a.jpg")).Dispose();
        using var device = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var begun = await device.PostAsync("/dav-sync/uploads?path=Photos%2Fa.jpg&size=2", content: null, Token);
        var id = (await begun.ReadJsonAsync(Token)).GetProperty("id").GetString();
        using var part = new ByteArrayContent([9, 9]);
        part.Headers.Add("Tidhold-Sha256", Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData([9, 9])));
        using var sent = await device.PutAsync($"/dav-sync/uploads/{id}?offset=0", part, Token);

        sent.IsSuccessStatusCode.Should().BeTrue(await sent.Content.ReadAsStringAsync(Token));
        await ProtectAsync(ana, "Photos");
        await ShouldBeProtectedAsync(device.PostAsync($"/dav-sync/uploads/{id}/publish", content: null, Token));

        (await ContentAsync(ana)).Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task Versions_WhenTheFolderIsProtected_CanNeitherBeRestoredNorDeleted()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Photos");
        (await ana.UploadAsync("Photos/a.jpg")).Dispose();
        (await ana.Api.SendContentAsync(HttpMethod.Put, "/api/files/content?path=Photos%2Fa.jpg&overwrite=true", new ByteArrayContent([9]), Token)).Dispose();
        var versions = await ana.GetJsonAsync("/api/files/versions?path=Photos%2Fa.jpg");
        var id = versions.GetProperty("versions")[0].GetProperty("id").GetGuid();
        await ProtectAsync(ana, "Photos");

        await ShouldBeProtectedAsync(ana.Api.PostAsync($"/api/files/versions/{id}/restore?path=Photos%2Fa.jpg", new { }, Token));
        await ShouldBeProtectedAsync(ana.Api.DeleteAsync($"/api/files/versions/{id}?path=Photos%2Fa.jpg", Token));
    }

    [Fact]
    public async Task Unlock_WhenThePasswordIsRight_AllowsChangesUntilTheTimeIsOver()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new TidholdServerFactory(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:ProtectedFolders:UnlockDuration"] = "00:10:00" },
            services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        using var ana = await PhotosAsync(factory);
        var id = await IdAsync(ana);

        using var unlocked = await ana.Api.PostAsync($"{Routes}/{id}/unlock", new { password = AccountSeeder.Password }, Token);
        using var renamed = await ana.MoveAsync("Photos/a.jpg", "Photos/b.jpg");
        clock.Advance(TimeSpan.FromMinutes(11));

        unlocked.StatusCode.Should().Be(HttpStatusCode.OK, await unlocked.Content.ReadAsStringAsync(Token));
        renamed.StatusCode.Should().Be(HttpStatusCode.OK);
        await ShouldBeProtectedAsync(ana.DeleteAsync("Photos/b.jpg"));
    }

    [Fact]
    public async Task Unlock_WhenThePasswordIsWrong_StaysLocked()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await PhotosAsync(factory);

        using var refused = await ana.Api.PostAsync($"{Routes}/{await IdAsync(ana)}/unlock", new { password = "not the password" }, Token);

        refused.IsSuccessStatusCode.Should().BeFalse();
        await ShouldBeProtectedAsync(ana.DeleteAsync("Photos/a.jpg"));
    }

    [Fact]
    public async Task Unlock_WhenTheAccountHasASecondFactor_AsksForItsCode()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await PhotosAsync(factory);
        await ana.Api.EnableAuthenticatorAsync(Token);
        var id = await IdAsync(ana);

        using var withoutCode = await ana.Api.PostAsync($"{Routes}/{id}/unlock", new { password = AccountSeeder.Password }, Token);
        var code = TotpCalculator.CodeFor(ana.Api.AuthenticatorKey ?? string.Empty, DateTimeOffset.UtcNow);
        using var withCode = await ana.Api.PostAsync($"{Routes}/{id}/unlock", new { password = AccountSeeder.Password, code }, Token);

        withoutCode.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        withCode.StatusCode.Should().Be(HttpStatusCode.OK, await withCode.Content.ReadAsStringAsync(Token));
    }

    [Fact]
    public async Task Unlock_WhenAnotherAccountAsks_FindsNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await PhotosAsync(factory);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var id = await IdAsync(ana);

        using var unlocked = await bob.Api.PostAsync($"{Routes}/{id}/unlock", new { password = AccountSeeder.Password }, Token);
        using var removed = await bob.Api.DeleteAsync($"{Routes}/{id}", Token);

        unlocked.StatusCode.Should().Be(HttpStatusCode.NotFound);
        removed.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Remove_WhenTheFolderIsLocked_IsRefusedUntilItIsUnlocked()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await PhotosAsync(factory);
        var id = await IdAsync(ana);

        await ShouldBeProtectedAsync(ana.Api.DeleteAsync($"{Routes}/{id}", Token));
        (await ana.Api.PostAsync($"{Routes}/{id}/unlock", new { password = AccountSeeder.Password }, Token)).Dispose();
        using var removed = await ana.Api.DeleteAsync($"{Routes}/{id}", Token);
        using var deleted = await ana.DeleteAsync("Photos/a.jpg");

        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Lock_WhenTheWorkIsDone_ProtectsAgainAtOnce()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await PhotosAsync(factory);
        var id = await IdAsync(ana);
        (await ana.Api.PostAsync($"{Routes}/{id}/unlock", new { password = AccountSeeder.Password }, Token)).Dispose();

        using var locked = await ana.Api.PostAsync($"{Routes}/{id}/lock", new { }, Token);

        locked.StatusCode.Should().Be(HttpStatusCode.OK);
        await ShouldBeProtectedAsync(ana.DeleteAsync("Photos/a.jpg"));
    }

    [Fact]
    public async Task Move_WhenTheFolderIsUnlocked_KeepsItsProtection()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await PhotosAsync(factory);
        var id = await IdAsync(ana);
        (await ana.Api.PostAsync($"{Routes}/{id}/unlock", new { password = AccountSeeder.Password }, Token)).Dispose();

        (await ana.MoveAsync("Photos", "Pictures")).Dispose();
        (await ana.Api.PostAsync($"{Routes}/{id}/lock", new { }, Token)).Dispose();

        await ShouldBeProtectedAsync(ana.DeleteAsync("Pictures/a.jpg"));
    }

    [Fact]
    public async Task Move_WhenItGoesIntoAnotherProtectedFolder_LeavesOneProtection()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await PhotosAsync(factory);
        await ana.CreateFolderAsync("Scans");
        await ProtectAsync(ana, "Scans");
        await UnlockAsync(ana, "Scans");

        using var moved = await ana.MoveAsync("Scans", "Photos/Scans");

        moved.StatusCode.Should().Be(HttpStatusCode.OK);
        (await PathsAsync(ana)).Should().Equal("Photos");
    }

    [Fact]
    public async Task Lock_WhenAChangeIsUnderWay_WaitsForItsEnd()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await PhotosAsync(factory);
        await UnlockAsync(ana, "Photos");
        var id = await IdAsync(ana);
        using var scope = factory.Services.CreateScope();
        var held = await scope.ServiceProvider.GetRequiredService<HomePathFollower>().HoldAsync(ana.UserId, Token);

        var locking = ana.Api.PostAsync($"{Routes}/{id}/lock", new { }, Token);
        var first = await Task.WhenAny(locking, Task.Delay(TimeSpan.FromMilliseconds(300), Token));
        held.Dispose();
        using var locked = await locking;

        first.Should().NotBeSameAs(locking);
        locked.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Protect_WhenItMeetsAnotherProtectedFolder_KeepsTheHighestOnly()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Family");
        await ana.CreateFolderAsync("Family/Photos");
        await ProtectAsync(ana, "Family/Photos");

        await ProtectAsync(ana, "Family");
        using var below = await ana.Api.PostAsync(Routes, new { path = "Family/Photos" }, Token);

        below.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var list = await ana.GetJsonAsync(Routes);
        list.GetProperty("folders").EnumerateArray().Select(folder => folder.GetProperty("path").GetString()).Should().Equal("Family");
    }

    [Theory]
    [InlineData("", HttpStatusCode.Conflict)]
    [InlineData("missing", HttpStatusCode.NotFound)]
    [InlineData("a.txt", HttpStatusCode.NotFound)]
    public async Task Protect_WhenThePathIsNoFolderOfTheHome_IsRefused(string path, HttpStatusCode expected)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("a.txt")).Dispose();

        using var response = await ana.Api.PostAsync(Routes, new { path }, Token);

        response.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task Protect_WhenTheAccountHasTheMost_IsRefused()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:ProtectedFolders:MaximumPerAccount"] = "1" });
        using var ana = await PhotosAsync(factory);
        await ana.CreateFolderAsync("Scans");

        using var response = await ana.Api.PostAsync(Routes, new { path = "Scans" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Space_WhenTheFolderIsProtected_TellsTheComputersUntilItIsUnlocked()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await PhotosAsync(factory);
        await ana.CreateFolderAsync("Photos/2026");
        using var whole = await DeviceAsync(factory, ana, "ana", "Laptop");
        using var inside = await FolderDeviceAsync(factory, ana, "ana", "Photos/2026");

        var before = await ProtectedOfAsync(whole);
        var below = await ProtectedOfAsync(inside);
        (await ana.Api.PostAsync($"{Routes}/{await IdAsync(ana)}/unlock", new { password = AccountSeeder.Password }, Token)).Dispose();

        before.Should().Equal("Photos");
        below.Should().Equal(string.Empty);
        (await ProtectedOfAsync(whole)).Should().BeEmpty();
    }

    private static async Task<string?[]> ProtectedOfAsync(HttpClient device)
    {
        using var response = await device.GetAsync("/dav-sync/space", Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return [.. (await response.ReadJsonAsync(Token)).GetProperty("protected").EnumerateArray().Select(path => path.GetString())];
    }

    private static async Task<ShareTestSession> PhotosAsync(TidholdServerFactory factory)
    {
        var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Photos");
        (await ana.UploadAsync("Photos/a.jpg")).Dispose();
        await ProtectAsync(ana, "Photos");
        return ana;
    }

    private static async Task ProtectAsync(ShareTestSession owner, string path)
    {
        using var response = await owner.Api.PostAsync(Routes, new { path }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Token));
    }

    private static async Task<Guid> IdAsync(ShareTestSession owner) =>
        (await owner.GetJsonAsync(Routes)).GetProperty("folders").EnumerateArray().Single().GetProperty("id").GetGuid();

    private static async Task UnlockAsync(ShareTestSession owner, string path)
    {
        var folder = (await owner.GetJsonAsync(Routes)).GetProperty("folders").EnumerateArray().Single(folder => string.Equals(folder.GetProperty("path").GetString(), path, StringComparison.Ordinal));
        using var unlocked = await owner.Api.PostAsync($"{Routes}/{folder.GetProperty("id").GetGuid()}/unlock", new { password = AccountSeeder.Password }, Token);
        unlocked.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static async Task<string?[]> PathsAsync(ShareTestSession owner) =>
        [.. (await owner.GetJsonAsync(Routes)).GetProperty("folders").EnumerateArray().Select(folder => folder.GetProperty("path").GetString())];

    private static async Task ShouldBeProtectedAsync(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        var body = await response.Content.ReadAsStringAsync(Token);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, body);
        JsonDocument.Parse(Encoding.UTF8.GetBytes(body)).RootElement.GetProperty("type").GetString().Should().Be("protected-folder");
    }

    private static async Task<byte[]> ContentAsync(ShareTestSession owner)
    {
        using var response = await owner.DownloadAsync("Photos/a.jpg");
        return await response.Content.ReadAsByteArrayAsync(Token);
    }

    private static async Task<JsonElement> ActivityAsync(ShareTestSession owner) => (await FeedAsync(owner)).Should().ContainSingle().Subject;

    private static async Task<List<JsonElement>> FeedAsync(ShareTestSession owner) =>
        [.. (await owner.GetJsonAsync("/api/activity")).GetProperty("entries").EnumerateArray()];
}
