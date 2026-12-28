using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Files;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>WebDAV under /dav/ with app passwords (ADR 0027).</summary>
public sealed class WebDavTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Propfind_WhenTheFolderHoldsMoreThanAListingMay_RefusesRatherThanHidingTheRest()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Dav:MaximumListingEntries"] = "2" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var device = await DavTestClients.DeviceAsync(factory, ana, "ana", "Laptop");
        await ana.UploadFileAsync("a.txt", [1]);
        await ana.UploadFileAsync("b.txt", [1]);
        using var whole = await device.SendAsync(DavTestClients.Propfind("/dav/", "1"), TestContext.Current.CancellationToken);
        await ana.UploadFileAsync("c.txt", [1]);

        using var tooMany = await device.SendAsync(DavTestClients.Propfind("/dav/", "1"), TestContext.Current.CancellationToken);
        using var itself = await device.SendAsync(DavTestClients.Propfind("/dav/", "0"), TestContext.Current.CancellationToken);

        whole.StatusCode.Should().Be(HttpStatusCode.MultiStatus);
        tooMany.StatusCode.Should().Be(HttpStatusCode.InsufficientStorage, "a program that mirrors the folder would delete what it does not see");
        itself.StatusCode.Should().Be(HttpStatusCode.MultiStatus);
    }

    [Fact]
    public async Task CreateAppPassword_WhenTheCurrentPasswordIsRight_ShowsThePasswordOnceAndListsItWithoutIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var created = await CreateAppPasswordAsync(ana, "Laptop");
        using var list = await ana.Api.Client.GetAsync(new Uri("/api/account/app-passwords", UriKind.Relative), Token);
        var listed = (await list.ReadJsonAsync(Token)).EnumerateArray().ToList();

        created.Password.Should().MatchRegex("^[a-z2-7]{4}(-[a-z2-7]{4}){7}$");
        listed.Should().ContainSingle();
        listed[0].GetProperty("name").GetString().Should().Be("Laptop");
        listed[0].TryGetProperty("password", out _).Should().BeFalse();
    }

    [Fact]
    public async Task CreateAppPassword_WhenTheCurrentPasswordIsWrong_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        using var response = await ana.Api.PostAsync("/api/account/app-passwords", new { name = "Laptop", currentPassword = "not the password" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreateAppPassword_WhenTheAccountHasTheMaximum_IsRefused()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Dav:MaximumAppPasswords", "1")));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await CreateAppPasswordAsync(ana, "Laptop");

        using var response = await ana.Api.PostAsync("/api/account/app-passwords", new { name = "Phone", currentPassword = AccountSeeder.Password }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Propfind_WithoutCredentials_AsksForBasicAuthentication()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(Propfind("/dav/", "1"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.Should().ContainSingle(header => header.Scheme == "Basic");
    }

    [Fact]
    public async Task Propfind_WithTheAccountPassword_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync("ana");
        using var client = DavClient(factory, "ana", AccountSeeder.Password);

        using var response = await client.SendAsync(Propfind("/dav/", "0"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Propfind_WithTheSessionCookie_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        using var response = await ana.Api.Client.SendAsync(Propfind("/dav/", "0"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task FilesApi_WithAnAppPassword_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var created = await CreateAppPasswordAsync(ana, "Laptop");
        using var client = DavClient(factory, "ana", created.Password);

        using var response = await client.GetAsync(new Uri("/api/files/list?path=", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Propfind_WithAWrongAppPassword_IsRefusedAndLogged()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync("ana");
        using var client = DavClient(factory, "ana", "aaaa-aaaa-aaaa-aaaa-aaaa-aaaa-aaaa-aaaa");

        using var response = await client.SendAsync(Propfind("/dav/", "0"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await factory.StopAndReadSecurityLogAsync(Token)).Should().Contain(line => line.Contains("event=app-password-failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Propfind_WhenTheAddressIsBlockedAfterFailures_RefusesEvenTheRightPassword()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:SignInProtection:AddressMaxFailures", "2")));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var created = await CreateAppPasswordAsync(ana, "Laptop");

        // Two different ones: a device that repeats a password that was revoked guesses nothing.
        foreach (var guess in new[] { "aaaa-aaaa-aaaa-aaaa-aaaa-aaaa-aaaa-aaaa", "bbbb-bbbb-bbbb-bbbb-bbbb-bbbb-bbbb-bbbb" })
        {
            using var wrong = DavClient(factory, "ana", guess);
            (await wrong.SendAsync(Propfind("/dav/", "0"), Token)).Dispose();
        }

        using var right = DavClient(factory, "ana", created.Password);
        using var response = await right.SendAsync(Propfind("/dav/", "0"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // fail2ban bans the address after a few of these lines: a phone that repeats an old password must not cut the household off.
    [Fact]
    public async Task Propfind_WhenADeviceRepeatsTheSameWrongPassword_LogsItOnce()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var device = DavClient(factory, "ana", "aaaa-aaaa-aaaa-aaaa-aaaa-aaaa-aaaa-aaaa");

        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var response = await device.SendAsync(Propfind("/dav/", "0"), Token);
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        (await factory.StopAndReadSecurityLogAsync(Token)).Should().ContainSingle(line => line.Contains("app-password-failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Propfind_WhenTheAppPasswordIsRevoked_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var created = await CreateAppPasswordAsync(ana, "Laptop");
        (await ana.Api.DeleteAsync($"/api/account/app-passwords/{created.Id}", Token)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var client = DavClient(factory, "ana", created.Password);

        using var response = await client.SendAsync(Propfind("/dav/", "0"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Propfind_WhenTheAccountIsDisabled_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var created = await CreateAppPasswordAsync(ana, "Laptop");
        await factory.DisableAsync(ana.UserId);
        using var client = DavClient(factory, "ana", created.Password);

        using var response = await client.SendAsync(Propfind("/dav/", "0"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Options_ForTheRoot_AnnouncesClassesOneAndTwo()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");

        using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Options, "/dav/"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.GetValues("DAV").Should().ContainSingle().Which.Should().Be("1, 2");
    }

    [Fact]
    public async Task Propfind_WithDepthOne_ListsTheFolderAndItsEntriesWithEscapedLinks()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Été 2024");
        (await ana.UploadAsync("notes.txt")).Dispose();
        var created = await CreateAppPasswordAsync(ana, "Laptop");
        using var client = DavClient(factory, "ana", created.Password);

        using var response = await client.SendAsync(Propfind("/dav/", "1"), Token);
        var responses = await MultistatusAsync(response);

        response.StatusCode.Should().Be((HttpStatusCode)207);
        responses.Select(entry => entry.Href).Should().Equal("/dav/", "/dav/%C3%89t%C3%A9%202024/", "/dav/notes.txt");
        responses[1].IsCollection.Should().BeTrue();
        responses[2].Length.Should().Be("3");
    }

    [Fact]
    public async Task Propfind_WithInfiniteDepth_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");

        using var response = await client.SendAsync(Propfind("/dav/", "infinity"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Propfind_ForAMissingPath_Returns404()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");

        using var response = await client.SendAsync(Propfind("/dav/missing.txt", "0"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Put_ThenGet_StoresTheFileAndReplacesItTheSecondTime()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");

        using var first = await client.PutAsync(new Uri("/dav/report.txt", UriKind.Relative), new StringContent("first"), Token);
        using var second = await client.PutAsync(new Uri("/dav/report.txt", UriKind.Relative), new StringContent("second"), Token);
        var content = await client.GetStringAsync(new Uri("/dav/report.txt", UriKind.Relative), Token);

        first.StatusCode.Should().Be(HttpStatusCode.Created);
        second.StatusCode.Should().Be(HttpStatusCode.NoContent);
        content.Should().Be("second");
    }

    [Fact]
    public async Task Put_WhenTheQuotaIsUsedUp_Returns507()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Quotas:DefaultBytes", "4")));
        using var client = await SignedInDavClientAsync(factory, "ana");

        using var response = await client.PutAsync(new Uri("/dav/big.txt", UriKind.Relative), new StringContent("too large"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.InsufficientStorage);
    }

    [Fact]
    public async Task Mkcol_WhenCalledTwiceOrWithoutParent_CreatesTheFolderOnceAndRefusesTheRest()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");

        using var created = await client.SendAsync(new HttpRequestMessage(new HttpMethod("MKCOL"), "/dav/Photos"), Token);
        using var again = await client.SendAsync(new HttpRequestMessage(new HttpMethod("MKCOL"), "/dav/Photos"), Token);
        using var orphan = await client.SendAsync(new HttpRequestMessage(new HttpMethod("MKCOL"), "/dav/Missing/Photos"), Token);

        created.StatusCode.Should().Be(HttpStatusCode.Created);
        again.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
        orphan.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Delete_WhenTheFileExists_MovesItToTheTrash()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("notes.txt")).Dispose();
        var created = await CreateAppPasswordAsync(ana, "Laptop");
        using var client = DavClient(factory, "ana", created.Password);

        using var response = await client.DeleteAsync(new Uri("/dav/notes.txt", UriKind.Relative), Token);
        using var trash = await ana.Api.Client.GetAsync(new Uri("/api/trash", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trash.Content.ReadAsStringAsync(Token)).Should().Contain("notes.txt");
    }

    [Fact]
    public async Task Move_ToAFreeName_RenamesTheFile()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/a.txt", UriKind.Relative), new StringContent("a"), Token)).Dispose();

        using var response = await client.SendAsync(Transfer("MOVE", "/dav/a.txt", "/dav/b%20c.txt", overwrite: null), Token);
        using var gone = await client.GetAsync(new Uri("/dav/a.txt", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await client.GetStringAsync(new Uri("/dav/b%20c.txt", UriKind.Relative), Token)).Should().Be("a");
        gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Move_OntoAnExistingFile_IsRefusedWithoutOverwriteAndReplacesWithIt()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/a.txt", UriKind.Relative), new StringContent("a"), Token)).Dispose();
        (await client.PutAsync(new Uri("/dav/b.txt", UriKind.Relative), new StringContent("b"), Token)).Dispose();

        using var refused = await client.SendAsync(Transfer("MOVE", "/dav/a.txt", "/dav/b.txt", overwrite: false), Token);
        using var replaced = await client.SendAsync(Transfer("MOVE", "/dav/a.txt", "/dav/b.txt", overwrite: true), Token);

        refused.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        replaced.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetStringAsync(new Uri("/dav/b.txt", UriKind.Relative), Token)).Should().Be("a");
    }

    [Fact]
    public async Task Move_WhenTheSourceIsLocked_IsRefusedAndKeepsTheDestination()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/a.txt", UriKind.Relative), new StringContent("a"), Token)).Dispose();
        (await client.PutAsync(new Uri("/dav/b.txt", UriKind.Relative), new StringContent("b"), Token)).Dispose();
        using var locked = await client.SendAsync(Lock("/dav/a.txt"), Token);

        using var response = await client.SendAsync(Transfer("MOVE", "/dav/a.txt", "/dav/b.txt", overwrite: true), Token);

        locked.StatusCode.Should().Be(HttpStatusCode.OK);
        response.StatusCode.Should().Be(HttpStatusCode.Locked);
        (await client.GetStringAsync(new Uri("/dav/b.txt", UriKind.Relative), Token)).Should().Be("b");
    }

    [Fact]
    public async Task Propfind_WhenTheFileIsLocked_NamesTheLockSoThatItCanBeReleased()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/a.txt", UriKind.Relative), new StringContent("a"), Token)).Dispose();
        using var locked = await client.SendAsync(Lock("/dav/a.txt"), Token);

        using var response = await client.SendAsync(Propfind("/dav/a.txt", "0"), Token);
        var body = await response.Content.ReadAsStringAsync(Token);

        body.Should().Contain("activelock").And.Contain(LockTokenOf(locked).Trim('<', '>'));
    }

    [Fact]
    public async Task Move_WithADestinationOutsideTheDavFolder_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/a.txt", UriKind.Relative), new StringContent("a"), Token)).Dispose();

        using var response = await client.SendAsync(Transfer("MOVE", "/dav/a.txt", "/api/a.txt", overwrite: null), Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Copy_OfAFolder_CopiesItsContentAndKeepsTheSource()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.SendAsync(new HttpRequestMessage(new HttpMethod("MKCOL"), "/dav/Photos"), Token)).Dispose();
        (await client.PutAsync(new Uri("/dav/Photos/a.txt", UriKind.Relative), new StringContent("a"), Token)).Dispose();

        using var response = await client.SendAsync(Transfer("COPY", "/dav/Photos", "/dav/Copy", overwrite: null), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await client.GetStringAsync(new Uri("/dav/Copy/a.txt", UriKind.Relative), Token)).Should().Be("a");
        (await client.GetStringAsync(new Uri("/dav/Photos/a.txt", UriKind.Relative), Token)).Should().Be("a");
    }

    [Fact]
    public async Task Copy_WhenTheQuotaCannotHoldIt_Returns507()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Quotas:DefaultBytes", "6")));
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/a.txt", UriKind.Relative), new StringContent("abcd"), Token)).Dispose();

        using var response = await client.SendAsync(Transfer("COPY", "/dav/a.txt", "/dav/b.txt", overwrite: null), Token);

        response.StatusCode.Should().Be(HttpStatusCode.InsufficientStorage);
    }

    [Fact]
    public async Task Copy_WhenManyRunAtOnce_StoresNoMoreThanTheQuotaHolds()
    {
        // The room a copy takes stays held until its size is counted: freed before, another copy could take it too.
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Quotas:DefaultBytes", "12"), ("Tidhold:Files:MaximumConcurrentUploadsPerUser", "32")));
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/a.txt", UriKind.Relative), new StringContent("abcd"), Token)).Dispose();

        var copies = await Task.WhenAll(Enumerable.Range(0, 32).Select(async index =>
        {
            using var response = await client.SendAsync(Transfer("COPY", "/dav/a.txt", $"/dav/copy-{index}.txt", overwrite: null), Token);
            return response.StatusCode;
        }));

        copies.Count(status => status == HttpStatusCode.Created).Should().BeLessThanOrEqualTo(2);
    }

    [Fact]
    public async Task Copy_WhenTheFolderGrowsBeyondTheQuotaDuringTheCopy_Returns507AndLeavesNothing()
    {
        using var factory = new TidholdServerFactory(
            Settings(("Tidhold:Quotas:DefaultBytes", "20")),
            services => services.AddSingleton<IFolderCopier, GrowingFolderCopier>());
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.SendAsync(new HttpRequestMessage(new HttpMethod("MKCOL"), "/dav/a"), Token)).Dispose();
        (await client.PutAsync(new Uri("/dav/a/one.txt", UriKind.Relative), new StringContent("abc"), Token)).Dispose();

        using var response = await client.SendAsync(Transfer("COPY", "/dav/a", "/dav/b", overwrite: null), Token);
        using var copy = await client.SendAsync(Propfind("/dav/b", "0"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.InsufficientStorage);
        copy.StatusCode.Should().Be(HttpStatusCode.NotFound);
        Directory.EnumerateFileSystemEntries(Path.Combine(factory.DataDirectory, "files", ".uploads")).Should().BeEmpty();
    }

    [Fact]
    public async Task Copy_WhenTheUserSendsTheMostUploadsAlready_Returns429()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Files:MaximumConcurrentUploadsPerUser", "1")));
        using var session = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = DavClient(factory, "ana", (await CreateAppPasswordAsync(session, "Laptop")).Password);
        (await client.PutAsync(new Uri("/dav/a.txt", UriKind.Relative), new StringContent("abc"), Token)).Dispose();
        using var busy = factory.Services.GetRequiredService<UploadSlots>().TryTake(session.UserId, 1);

        using var response = await client.SendAsync(Transfer("COPY", "/dav/a.txt", "/dav/b.txt", overwrite: null), Token);

        busy.Should().NotBeNull();
        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Copy_WhenTheQuotaCannotHoldIt_KeepsTheDestinationItWouldReplace()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Quotas:DefaultBytes", "6")));
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/a.txt", UriKind.Relative), new StringContent("abcd"), Token)).Dispose();
        (await client.PutAsync(new Uri("/dav/b.txt", UriKind.Relative), new StringContent("x"), Token)).Dispose();

        using var response = await client.SendAsync(Transfer("COPY", "/dav/a.txt", "/dav/b.txt", overwrite: true), Token);
        var kept = await client.GetStringAsync(new Uri("/dav/b.txt", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.InsufficientStorage);
        kept.Should().Be("x");
    }

    [Fact]
    public async Task Move_OntoTheFolderThatHoldsTheSource_IsRefusedAndKeepsTheFolder()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.SendAsync(new HttpRequestMessage(new HttpMethod("MKCOL"), "/dav/a"), Token)).Dispose();
        (await client.PutAsync(new Uri("/dav/a/b.txt", UriKind.Relative), new StringContent("abc"), Token)).Dispose();

        using var response = await client.SendAsync(Transfer("MOVE", "/dav/a/b.txt", "/dav/a", overwrite: true), Token);
        using var source = await client.SendAsync(Propfind("/dav/a/b.txt", "0"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        source.StatusCode.Should().Be(HttpStatusCode.MultiStatus);
    }

    [Fact]
    public async Task SignOutEverywhere_WhenTheAccountHasAppPasswords_RevokesThem()
    {
        using var factory = new TidholdServerFactory();
        using var session = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = DavClient(factory, "ana", (await CreateAppPasswordAsync(session, "Laptop")).Password);

        (await session.Api.PostAsync("/api/account/sign-out-everywhere", body: null, Token)).Dispose();
        using var response = await client.SendAsync(Propfind("/dav/", "0"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ResetLink_WhenUsed_RevokesTheAppPasswords()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var client = DavClient(factory, "bob", (await CreateAppPasswordAsync(bob, "Laptop")).Password);
        await administrator.ReauthenticateAsync(Token);
        using var issued = await administrator.PostAsync($"/api/admin/users/{bob.UserId}/reset-link", body: null, Token);
        var token = (await issued.ReadJsonAsync(Token)).GetProperty("token").GetString() ?? string.Empty;
        using var visitor = await ApiSession.StartAsync(factory, Token);

        using var set = await visitor.SetPasswordWithLinkAsync(token, $"Reset-{Guid.NewGuid():N}", Token);
        using var response = await client.SendAsync(Propfind("/dav/", "0"), Token);

        set.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Lock_ThenUnlock_HandsOutATokenAndReleasesIt()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        var body = "<?xml version=\"1.0\"?><d:lockinfo xmlns:d=\"DAV:\"><d:lockscope><d:exclusive/></d:lockscope><d:locktype><d:write/></d:locktype></d:lockinfo>";

        using var locked = await client.SendAsync(new HttpRequestMessage(new HttpMethod("LOCK"), "/dav/new.txt") { Content = new StringContent(body, Encoding.UTF8, "application/xml") }, Token);
        var lockToken = locked.Headers.GetValues("Lock-Token").Single();
        using var unlock = new HttpRequestMessage(new HttpMethod("UNLOCK"), "/dav/new.txt");
        unlock.Headers.TryAddWithoutValidation("Lock-Token", lockToken);
        using var unlocked = await client.SendAsync(unlock, Token);

        locked.IsSuccessStatusCode.Should().BeTrue();
        (await locked.Content.ReadAsStringAsync(Token)).Should().Contain("opaquelocktoken:");
        unlocked.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Proppatch_WhenPropertiesAreSent_AnswersEachAsSet()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/a.txt", UriKind.Relative), new StringContent("a"), Token)).Dispose();
        var body = "<?xml version=\"1.0\"?><d:propertyupdate xmlns:d=\"DAV:\" xmlns:z=\"urn:schemas-microsoft-com:\"><d:set><d:prop><z:Win32LastModifiedTime>Mon, 21 Dec 2026 08:00:00 GMT</z:Win32LastModifiedTime></d:prop></d:set></d:propertyupdate>";

        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod("PROPPATCH"), "/dav/a.txt") { Content = new StringContent(body, Encoding.UTF8, "application/xml") }, Token);
        var text = await response.Content.ReadAsStringAsync(Token);

        response.StatusCode.Should().Be((HttpStatusCode)207);
        text.Should().Contain("Win32LastModifiedTime").And.Contain("200 OK");
    }

    [Fact]
    public async Task Proppatch_WithADocumentType_IsRefusedWithoutReadingIt()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/a.txt", UriKind.Relative), new StringContent("a"), Token)).Dispose();
        var body = "<?xml version=\"1.0\"?><!DOCTYPE d [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><d:propertyupdate xmlns:d=\"DAV:\"><d:set><d:prop><d:x>&x;</d:x></d:prop></d:set></d:propertyupdate>";

        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod("PROPPATCH"), "/dav/a.txt") { Content = new StringContent(body, Encoding.UTF8, "application/xml") }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Proppatch_WhenTheXmlDeclarationHoldsInvalidBytes_IsRefusedWith400()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/a.txt", UriKind.Relative), new StringContent("a"), Token)).Dispose();
        // Found by AFL++ (fuzz/findings/dav-xml): .NET's asynchronous XML reader throws ArgumentOutOfRangeException on it.
        var body = Convert.FromHexString("3C3F786D6C2076657273696F6E3D22312E308B8B8B8B8B8B8BCECECECECECECECECECECECECECECECECECECECECECECECECECECECECECE8B8B8B223F3E3C446F6E3D22312E306E733A443D22726E3A78223E3C443E3C444E70726F703E3C5A3A6F723E41");

        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod("PROPPATCH"), "/dav/a.txt") { Content = new ByteArrayContent(body) }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Post_OnAPath_IsRefusedWith405()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");

        using var response = await client.PostAsync(new Uri("/dav/a.txt", UriKind.Relative), new StringContent("a"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task Get_OfAFile_IsAnAttachmentOfAnOpaqueType()
    {
        using var factory = new TidholdServerFactory();
        using var client = await SignedInDavClientAsync(factory, "ana");
        (await client.PutAsync(new Uri("/dav/page.html", UriKind.Relative), new StringContent("<script>alert(1)</script>"), Token)).Dispose();

        using var response = await client.GetAsync(new Uri("/dav/page.html", UriKind.Relative), Token);

        response.Content.Headers.ContentType.Should().NotBeNull();
        response.Content.Headers.ContentType.MediaType.Should().Be("application/octet-stream");
    }

    [Fact]
    public async Task Dav_WhenTheModuleIsOff_IsNotServedAndNotListed()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Dav:Enabled", "false")));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(Propfind("/dav/", "0"), Token);
        var state = await ana.Api.GetStateAsync(Token);

        response.StatusCode.Should().NotBe((HttpStatusCode)207);
        state.GetProperty("modules").EnumerateArray().Select(module => module.GetString()).Should().NotContain("dav");
    }

    [Fact]
    public async Task State_WhenTheModuleIsOn_ListsIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var state = await ana.Api.GetStateAsync(Token);

        state.GetProperty("modules").EnumerateArray().Select(module => module.GetString()).Should().Contain("dav");
    }

    private static Dictionary<string, string> Settings(params (string Key, string Value)[] values) =>
        values.ToDictionary(value => value.Key, value => value.Value, StringComparer.Ordinal);

    private static async Task<HttpClient> SignedInDavClientAsync(TidholdServerFactory factory, string userName)
    {
        using var session = await ShareTestSession.SignInAsync(factory, userName);
        var created = await CreateAppPasswordAsync(session, "Laptop");
        return DavClient(factory, userName, created.Password);
    }

    private static HttpClient DavClient(TidholdServerFactory factory, string userName, string password) => Client(factory, userName, password);

    /// <summary>A copier whose source gains a file while it copies, as when a client moves one in during a long copy.</summary>
    private sealed class GrowingFolderCopier(HomeMoveCopier copier) : IFolderCopier
    {
        public async Task CopyAsync(string source, string staging, Action<long> progress, CancellationToken cancellationToken)
        {
            await copier.CopyAsync(source, staging, progress, cancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(staging, "moved-in.bin"), new byte[100], cancellationToken);
        }
    }
}
