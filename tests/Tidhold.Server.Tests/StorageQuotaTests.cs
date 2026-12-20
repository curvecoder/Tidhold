using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

public sealed class StorageQuotaTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> DefaultQuota(long bytes) =>
        new(StringComparer.Ordinal) { ["Tidhold:Quotas:DefaultBytes"] = bytes.ToString(System.Globalization.CultureInfo.InvariantCulture) };

    [Fact]
    public async Task Upload_WhenTheDefaultQuotaIsUsedUp_Answers507()
    {
        using var factory = new TidholdServerFactory(DefaultQuota(5));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("first.txt")).StatusCode.Should().Be(HttpStatusCode.Created);

        using var response = await ana.UploadAsync("second.txt");

        response.StatusCode.Should().Be(HttpStatusCode.InsufficientStorage);
        (await ana.NamesAsync(string.Empty)).Should().Equal("first.txt");
    }

    [Fact]
    public async Task Upload_WhenTheAccountHasNoLimit_IgnoresTheDefault()
    {
        using var factory = new TidholdServerFactory(DefaultQuota(5));
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await SetQuotaAsync(administrator, ana.UserId, 0)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ana.UploadAsync("first.txt")).Dispose();

        using var response = await ana.UploadAsync("second.txt");

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Upload_WhenTheAccountHasItsOwnLimit_UsesIt()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await SetQuotaAsync(administrator, ana.UserId, 4)).Dispose();
        (await ana.UploadAsync("first.txt")).Dispose();

        using var response = await ana.UploadAsync("second.txt");

        response.StatusCode.Should().Be(HttpStatusCode.InsufficientStorage);
    }

    [Fact]
    public async Task Upload_InASharedFolder_CountsAgainstTheOwner()
    {
        using var factory = new TidholdServerFactory(DefaultQuota(5));
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await SetQuotaAsync(administrator, bob.UserId, 0)).Dispose();
        await ana.CreateFolderAsync("Family");
        var share = await ana.ShareAsync("Family");
        (await ana.GrantAsync(share, "user", bob.UserId, "write")).Dispose();
        (await ana.UploadAsync("mine.txt")).Dispose();

        using var response = await bob.UploadAsync("from-bob.txt", share);

        response.StatusCode.Should().Be(HttpStatusCode.InsufficientStorage);
    }

    [Fact]
    public async Task Upload_AfterTheTrashIsEmptied_IsAcceptedAgain()
    {
        using var factory = new TidholdServerFactory(DefaultQuota(5));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("old.txt")).Dispose();
        (await ana.DeleteAsync("old.txt")).Dispose();
        (await ana.UploadAsync("refused.txt")).StatusCode.Should().Be(HttpStatusCode.InsufficientStorage);
        (await ana.Api.DeleteAsync("/api/trash", Token)).Dispose();

        using var response = await ana.UploadAsync("new.txt");

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Upload_WhenItReplacesAFile_CountsOnlyTheDifference()
    {
        using var factory = new TidholdServerFactory(DefaultQuota(5));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("notes.txt")).Dispose();

        using var response = await ana.Api.SendContentAsync(HttpMethod.Put, "/api/files/content?path=notes.txt&overwrite=true", new ByteArrayContent([4, 5, 6]), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Storage_ForTheSignedInUser_ShowsUsageAndLimit()
    {
        using var factory = new TidholdServerFactory(DefaultQuota(5));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("notes.txt")).Dispose();

        var storage = await ana.GetJsonAsync("/api/account/storage");

        storage.GetProperty("usedBytes").GetInt64().Should().Be(3);
        storage.GetProperty("limitBytes").GetInt64().Should().Be(5);
    }

    [Fact]
    public async Task ListUsers_ForAnAdministrator_ShowsQuotaAndUsage()
    {
        using var factory = new TidholdServerFactory(DefaultQuota(5));
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("notes.txt")).Dispose();
        (await SetQuotaAsync(administrator, ana.UserId, 10)).Dispose();

        var users = await administrator.Client.GetFromJsonAsync<JsonElement>("/api/admin/users", Token);

        var entry = users.EnumerateArray().Single(user => string.Equals(user.GetProperty("userName").GetString(), "ana", StringComparison.Ordinal));
        entry.GetProperty("quotaBytes").GetInt64().Should().Be(10);
        entry.GetProperty("limitBytes").GetInt64().Should().Be(10);
        entry.GetProperty("usedBytes").GetInt64().Should().Be(3);
    }

    [Fact]
    public async Task SetQuota_WhenNegative_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var bob = await factory.CreateUserAsync("bob");

        using var response = await SetQuotaAsync(administrator, bob, -1);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SetQuota_AboveTheLargestExactNumber_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");

        using var response = await SetQuotaAsync(administrator, bob.UserId, 9_007_199_254_740_993L);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static Task<HttpResponseMessage> SetQuotaAsync(ApiSession administrator, Guid userId, long? bytes) =>
        administrator.SendContentAsync(HttpMethod.Put, $"/api/admin/users/{userId}/quota", JsonContent.Create(new { bytes }), Token);
}
