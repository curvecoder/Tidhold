using System.Net;
using AwesomeAssertions;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>App passwords limited to one folder of the account (ADR 0044).</summary>
public sealed class AppPasswordFolderTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreateAppPassword_WithAFolder_ListsTheFolderAndLeavesOthersWithout()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        await CreateAppPasswordAsync(ana, "Laptop");

        using var created = await RequestFolderPasswordAsync(ana, "KeePass", "/Vault/");
        var listed = (await ana.GetJsonAsync("/api/account/app-passwords")).EnumerateArray().ToList();

        created.StatusCode.Should().Be(HttpStatusCode.Created);
        (await created.ReadJsonAsync(Token)).GetProperty("folder").GetString().Should().Be("Vault");
        listed.Select(password => password.GetProperty("folder").GetString()).Should().BeEquivalentTo("Vault", null);
    }

    [Theory]
    [InlineData("Missing")]
    [InlineData("../Vault")]
    [InlineData("Vault/../..")]
    [InlineData("Vault\\..\\..")]
    [InlineData("notes.txt")]
    public async Task CreateAppPassword_WhenTheFolderIsNotAFolderOfTheHome_IsRefused(string folder)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        (await ana.UploadAsync("notes.txt")).Dispose();

        using var response = await RequestFolderPasswordAsync(ana, "KeePass", folder);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ana.GetJsonAsync("/api/account/app-passwords")).EnumerateArray().Should().BeEmpty();
    }

    [Fact]
    public async Task Propfind_WithAFolderPassword_ShowsTheFolderAsTheRoot()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        (await ana.UploadAsync("Vault/db.kdbx")).Dispose();
        (await ana.UploadAsync("secret.txt")).Dispose();
        using var client = await FolderDeviceAsync(factory, ana, "ana", "Vault");

        using var response = await client.SendAsync(Propfind("/dav/", "1"), Token);

        response.StatusCode.Should().Be((HttpStatusCode)207);
        (await MultistatusAsync(response)).Select(entry => entry.Href).Should().Equal("/dav/", "/dav/db.kdbx");
    }

    [Fact]
    public async Task Move_WhenKeePassSavesThroughATemporaryFile_ReplacesTheDatabase()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        (await ana.UploadAsync("Vault/db.kdbx")).Dispose();
        using var client = await FolderDeviceAsync(factory, ana, "ana", "Vault");

        // KeePass writes the new content beside the database, deletes the database, then renames the new file to its name.
        using var content = new ByteArrayContent([7, 7, 7]);
        using var written = await client.PutAsync("/dav/db.kdbx.tmp", content, Token);
        using var deleted = await client.DeleteAsync("/dav/db.kdbx", Token);
        using var renamed = await client.SendAsync(Transfer("MOVE", "/dav/db.kdbx.tmp", "/dav/db.kdbx", overwrite: null), Token);
        var saved = await client.GetByteArrayAsync("/dav/db.kdbx", Token);
        using var temporary = await client.GetAsync("/dav/db.kdbx.tmp", Token);

        written.StatusCode.Should().Be(HttpStatusCode.Created);
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        renamed.StatusCode.Should().Be(HttpStatusCode.Created);
        saved.Should().Equal(7, 7, 7);
        temporary.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("/dav/../secret.txt")]
    [InlineData("/dav/%2E%2E/secret.txt")]
    [InlineData("/dav/..%2Fsecret.txt")]
    [InlineData("/dav/..%2fsecret.txt")]
    [InlineData("/dav/..%5Csecret.txt")]
    [InlineData("/dav/%252E%252E/secret.txt")]
    public async Task Get_WithAFolderPassword_CannotReachAFileOutsideTheFolder(string path)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        (await ana.UploadAsync("secret.txt")).Dispose();
        using var client = await FolderDeviceAsync(factory, ana, "ana", "Vault");

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("http://localhost" + path, UriKind.Absolute));
        using var response = await client.SendAsync(request, Token);

        response.IsSuccessStatusCode.Should().BeFalse();
        (await response.Content.ReadAsByteArrayAsync(Token)).Should().NotEqual([1, 2, 3]);
    }

    [Fact]
    public async Task Put_WithAFolderPassword_WritesInsideTheFolder()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        using var client = await FolderDeviceAsync(factory, ana, "ana", "Vault");

        using var response = await client.PutAsync(new Uri("/dav/db.kdbx", UriKind.Relative), new StringContent("database"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await ana.NamesAsync("Vault")).Should().Equal("db.kdbx");
        (await ana.NamesAsync(string.Empty)).Should().Equal("Vault");
    }

    [Fact]
    public async Task Move_WithAFolderPassword_CannotMoveAFileOutOfTheFolder()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        (await ana.UploadAsync("Vault/db.kdbx")).Dispose();
        using var client = await FolderDeviceAsync(factory, ana, "ana", "Vault");

        using var response = await client.SendAsync(Transfer("MOVE", "/dav/db.kdbx", "/dav/../db.kdbx", overwrite: null), Token);

        response.IsSuccessStatusCode.Should().BeFalse();
        (await ana.NamesAsync("Vault")).Should().Equal("db.kdbx");
        (await ana.NamesAsync(string.Empty)).Should().Equal("Vault");
    }

    [Fact]
    public async Task Delete_WithAFolderPassword_CannotDeleteTheFolderItself()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        using var client = await FolderDeviceAsync(factory, ana, "ana", "Vault");

        using var response = await client.DeleteAsync(new Uri("/dav/", UriKind.Relative), Token);

        response.IsSuccessStatusCode.Should().BeFalse();
        (await ana.NamesAsync(string.Empty)).Should().Equal("Vault");
    }

    [Theory]
    [InlineData("/dav-shares/")]
    [InlineData("/dav-shares/Photos%20(bob)/")]
    public async Task Propfind_WhenAFolderPasswordOpensTheShares_IsRefused(string path)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await bob.CreateFolderAsync("Photos");
        var share = await bob.ShareAsync("Photos");
        (await bob.GrantAsync(share, "user", ana.UserId, "write")).Dispose();
        await ana.CreateFolderAsync("Vault");
        using var client = await FolderDeviceAsync(factory, ana, "ana", "Vault");

        using var response = await client.SendAsync(Propfind(path, "1"), Token);

        ((int)response.StatusCode).Should().BeOneOf(403, 404);
    }

    [Fact]
    public async Task Propfind_WhenTheFolderWasRenamed_FollowsIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        (await ana.UploadAsync("Vault/db.kdbx")).Dispose();
        using var client = await FolderDeviceAsync(factory, ana, "ana", "Vault");

        (await ana.MoveAsync("Vault", "Passwords")).Dispose();
        using var response = await client.SendAsync(Propfind("/dav/", "1"), Token);
        var listed = (await ana.GetJsonAsync("/api/account/app-passwords")).EnumerateArray().Single();

        (await MultistatusAsync(response)).Select(entry => entry.Href).Should().Equal("/dav/", "/dav/db.kdbx");
        listed.GetProperty("folder").GetString().Should().Be("Passwords");
    }

    [Fact]
    public async Task Propfind_WhenTheFolderWasDeleted_ShowsNothingElseOfTheHome()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        (await ana.UploadAsync("secret.txt")).Dispose();
        using var client = await FolderDeviceAsync(factory, ana, "ana", "Vault");

        (await ana.DeleteAsync("Vault")).Dispose();
        using var response = await client.SendAsync(Propfind("/dav/", "1"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Propfind_WhenTheFolderWasDeletedThenCreatedAgain_ShowsNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        using var client = await FolderDeviceAsync(factory, ana, "ana", "Vault");

        (await ana.DeleteAsync("Vault")).Dispose();
        await ana.CreateFolderAsync("Vault");
        (await ana.UploadAsync("Vault/private.txt")).Dispose();
        using var response = await client.SendAsync(Propfind("/dav/", "1"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Propfind_WhenAnotherFolderReplacedTheFolder_ShowsNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        await ana.CreateFolderAsync("Private");
        (await ana.UploadAsync("Private/diary.txt")).Dispose();
        using var limited = await FolderDeviceAsync(factory, ana, "ana", "Vault");
        using var full = await DeviceAsync(factory, ana, "ana", "Laptop");

        using var moved = await full.SendAsync(Transfer("MOVE", "/dav/Private", "/dav/Vault", overwrite: true), Token);
        using var response = await limited.SendAsync(Propfind("/dav/", "1"), Token);

        moved.IsSuccessStatusCode.Should().BeTrue();
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ListAppPasswords_WhenTheFolderWasDeleted_SaysTheFolderIsDetached()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        await ana.CreateFolderAsync("Notes");
        using var vault = await RequestFolderPasswordAsync(ana, "KeePass", "Vault");
        using var notes = await RequestFolderPasswordAsync(ana, "Notes", "Notes");

        (await ana.DeleteAsync("Vault")).Dispose();
        var listed = (await ana.GetJsonAsync("/api/account/app-passwords")).EnumerateArray()
            .ToDictionary(password => password.GetProperty("name").GetString() ?? string.Empty, DetachedOf, StringComparer.Ordinal);

        listed.Should().Equal(new Dictionary<string, bool?>(StringComparer.Ordinal) { ["KeePass"] = true, ["Notes"] = false });
    }

    [Fact]
    public async Task Propfind_WithAFolderPassword_LeavesTheQuotaOfTheAccountOut()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        using var limited = await FolderDeviceAsync(factory, ana, "ana", "Vault");
        using var full = await DeviceAsync(factory, ana, "ana", "Laptop");

        using var folder = await limited.SendAsync(Propfind("/dav/", "0"), Token);
        using var home = await full.SendAsync(Propfind("/dav/", "0"), Token);

        (await home.Content.ReadAsStringAsync(Token)).Should().Contain("quota-used-bytes");
        (await folder.Content.ReadAsStringAsync(Token)).Should().NotContain("quota-used-bytes").And.NotContain("quota-available-bytes");
    }

    private static bool? DetachedOf(System.Text.Json.JsonElement password) =>
        password.TryGetProperty("folderDetached", out var detached) ? detached.GetBoolean() : null;

    // Windows ignores the case of names: there the destination holds the source under another spelling.
    [Fact]
    public async Task Move_WhenTheDestinationHoldsTheSourceUnderAnotherCase_LosesNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("docs");
        await ana.UploadFileAsync("docs/file.txt", [1]);
        var (_, password) = await DavTestClients.CreateAppPasswordAsync(ana, "Laptop");
        using var client = DavTestClients.Client(factory, "ana", password);

        using var moved = await client.SendAsync(Transfer("MOVE", "/dav/Docs/file.txt", "/dav/docs", overwrite: true), Token);
        using var kept = await client.GetAsync(new Uri("/dav/docs/file.txt", UriKind.Relative), Token);

        moved.IsSuccessStatusCode.Should().BeFalse();
        kept.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
