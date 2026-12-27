using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Tidhold.Server.Files;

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
    public async Task Upload_WhenTheVersionOfTheReplacedFileDoesNotFitBesideIt_KeepsNoVersionAndStaysUnderTheLimit()
    {
        using var factory = new TidholdServerFactory(DefaultQuota(10));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await PutAsync(ana, "notes.txt", new ByteArrayContent(new byte[4]))).Dispose();

        // A body without a length holds nothing of the quota when it starts.
        using var body = new HeldContent(9);
        body.Release();
        using var response = await PutAsync(ana, "notes.txt", body);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await ana.GetJsonAsync("/api/account/storage")).GetProperty("usedBytes").GetInt64().Should().Be(9);
    }

    [Fact]
    public async Task Upload_WhenTheFileItReplacesShrankMeanwhile_CountsWhatItFreesNow()
    {
        var settings = DefaultQuota(6);
        settings["Tidhold:Versions:Enabled"] = "false";
        using var factory = new TidholdServerFactory(settings);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await PutAsync(ana, "notes.txt", new ByteArrayContent(new byte[6]))).Dispose();
        using var body = new HeldContent(6);
        var slow = PutAsync(ana, "notes.txt", body);
        await WaitForPartialFileAsync(factory);

        (await PutAsync(ana, "notes.txt", new ByteArrayContent(new byte[1]))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await PutAsync(ana, "other.txt", new ByteArrayContent(new byte[5]))).StatusCode.Should().Be(HttpStatusCode.Created);
        body.Release();
        using var response = await slow;

        response.StatusCode.Should().Be(HttpStatusCode.InsufficientStorage);
        (await ana.GetJsonAsync("/api/account/storage")).GetProperty("usedBytes").GetInt64().Should().Be(6);
    }

    private static Task<HttpResponseMessage> PutAsync(ShareTestSession session, string path, HttpContent content) =>
        session.Api.SendContentAsync(HttpMethod.Put, $"/api/files/content?path={path}&overwrite=true", content, Token);

    // The partial file shows that the server took the request, and so that it measured the file to replace.
    private static async Task WaitForPartialFileAsync(TidholdServerFactory factory)
    {
        var uploads = Path.Combine(factory.DataDirectory, "files", FileEndpoints.UploadsFolder);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        while (!Directory.Exists(uploads) || !Directory.EnumerateFiles(uploads).Any())
        {
            await Task.Delay(20, limit.Token);
        }
    }

    /// <summary>A body of zeros sent without its length, whose bytes wait for <see cref="Release"/>.</summary>
    private sealed class HeldContent(int length) : HttpContent
    {
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _released.TrySetResult();

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await stream.FlushAsync(Token);
            await _released.Task;
            await stream.WriteAsync(new byte[length], Token);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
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
