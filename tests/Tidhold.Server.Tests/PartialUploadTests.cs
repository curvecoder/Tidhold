using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using Tidhold.Server.Sync;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>Large files sent in parts, resumed after a cut, and published whole (ADR 0059).</summary>
public sealed class PartialUploadTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Publish_WhenEveryPartArrived_PutsTheWholeFileInPlace()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var date = new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero);

        var id = await BeginAsync(client, "film.mkv", 10);
        (await PartAsync(client, id, 0, "hello")).Should().Be((HttpStatusCode.OK, 5));
        var before = await ana.NamesAsync(string.Empty);
        (await PartAsync(client, id, 5, "world")).Should().Be((HttpStatusCode.OK, 10));
        using var published = await PublishAsync(client, id, request => request.Headers.TryAddWithoutValidation("Tidhold-Modified-At", date.ToString("O")));
        using var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/dav/film.mkv"), Token);

        before.Should().BeEmpty("nothing shows before the file is whole");
        published.StatusCode.Should().Be(HttpStatusCode.NoContent);
        published.Headers.ETag.Should().Be(head.Headers.ETag);
        (await client.GetStringAsync(new Uri("/dav/film.mkv", UriKind.Relative), Token)).Should().Be("helloworld");
        (await StateAsync(client, id)).Status.Should().Be(HttpStatusCode.NotFound);
        Waiting(factory).Should().BeEmpty();
    }

    [Fact]
    public async Task Part_WhenTheServerStoppedInTheMiddle_GoesOnFromTheLastCheckedByte()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var id = await BeginAsync(client, "film.mkv", 10);
        await PartAsync(client, id, 0, "hello");

        // What a part cut by a crash leaves: bytes past the ones the row counts.
        await File.AppendAllTextAsync(Waiting(factory).Single(), "garbage", Token);
        var state = await StateAsync(client, id);
        var part = await PartAsync(client, id, 5, "world");
        using var published = await PublishAsync(client, id);

        state.Should().Be((HttpStatusCode.OK, 5));
        part.Status.Should().Be(HttpStatusCode.OK);
        published.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetStringAsync(new Uri("/dav/film.mkv", UriKind.Relative), Token)).Should().Be("helloworld");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task Part_WhenTheWaitingBytesAreGone_StartsAgainInsteadOfFillingWithZeros(int left)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var id = await BeginAsync(client, "film.mkv", 10);
        await PartAsync(client, id, 0, "hello");
        var waiting = Waiting(factory).Single();
        if (left == 0)
        {
            File.Delete(waiting);
        }
        else
        {
            await File.WriteAllTextAsync(waiting, "hel", Token);
        }

        var part = await PartAsync(client, id, 5, "world");
        using var published = await PublishAsync(client, id);

        part.Status.Should().Be(HttpStatusCode.Gone);
        published.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ana.NamesAsync(string.Empty)).Should().BeEmpty();
    }

    [Fact]
    public async Task Part_WhenItsContentDoesNotMatchItsDigest_IsNotKept()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var id = await BeginAsync(client, "film.mkv", 5);

        var damaged = await PartAsync(client, id, 0, "hellO", digestOf: "hello");
        var state = await StateAsync(client, id);
        var again = await PartAsync(client, id, 0, "hello");

        damaged.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        state.Received.Should().Be(0);
        again.Should().Be((HttpStatusCode.OK, 5));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(9)]
    [InlineData(-1)]
    public async Task Part_WhenItDoesNotStartWhereTheLastOneEnded_SaysWhereToGoOn(long offset)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var id = await BeginAsync(client, "film.mkv", 10);
        await PartAsync(client, id, 0, "hello");

        (await PartAsync(client, id, offset, "x")).Should().Be((HttpStatusCode.Conflict, 5));
    }

    [Theory]
    [InlineData("hello world, too long")]
    [InlineData("")]
    public async Task Part_WhenItIsEmptyOrGoesPastTheFile_IsRefused(string text)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var id = await BeginAsync(client, "film.mkv", 10);

        (await PartAsync(client, id, 0, text)).Status.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Publish_WhenPartsAreMissing_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var id = await BeginAsync(client, "film.mkv", 10);
        await PartAsync(client, id, 0, "hello");

        using var response = await PublishAsync(client, id);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ana.NamesAsync(string.Empty)).Should().BeEmpty();
    }

    [Fact]
    public async Task Publish_WhenTheFileChangedMeanwhile_KeepsTheOtherVersionAndTheParts()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        (await client.PutAsync("/dav/a.txt", new StringContent("one"), Token)).Dispose();
        using var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/dav/a.txt"), Token);
        var seen = head.Headers.ETag?.ToString();
        var id = await BeginAsync(client, "a.txt", 5);
        await PartAsync(client, id, 0, "hello");
        (await client.PutAsync("/dav/a.txt", new StringContent("another"), Token)).Dispose();

        using var response = await PublishAsync(client, id, request => request.Headers.TryAddWithoutValidation("If-Match", seen));

        response.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        (await client.GetStringAsync(new Uri("/dav/a.txt", UriKind.Relative), Token)).Should().Be("another");
        (await StateAsync(client, id)).Should().Be((HttpStatusCode.OK, 5));
    }

    [Fact]
    public async Task Begin_WhenTheUploadsThatWaitUseTheQuota_IsRefused()
    {
        using var factory = new TidholdServerFactory(settings: new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Quotas:DefaultBytes"] = "100" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        await BeginAsync(client, "a", 60);

        using var response = await client.PostAsync("/dav-sync/uploads?path=b&size=60", content: null, Token);

        response.StatusCode.Should().Be(HttpStatusCode.InsufficientStorage);
    }

    // The part under way is already in what the first upload will take.
    [Fact]
    public async Task Begin_WhenAPartOfAnotherUploadIsArriving_CountsItOnce()
    {
        using var factory = WithQuota(100);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var id = await BeginAsync(client, "a", 60);
        var goOn = new TaskCompletionSource();

        // A client that follows redirections reads the whole body before it sends anything.
        using var direct = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false });
        direct.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;
        var part = SendHeldAsync(direct, id, new HeldContent(new byte[32], goOn.Task));
        await UntilHeldAsync(factory, 32);

        using var response = await client.PostAsync("/dav-sync/uploads?path=b&size=20", content: null, Token);
        using var tooLarge = await client.PostAsync("/dav-sync/uploads?path=c&size=30", content: null, Token);
        goOn.SetResult();

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        tooLarge.StatusCode.Should().Be(HttpStatusCode.InsufficientStorage);
        (await part).Should().Be(HttpStatusCode.OK);
    }

    // The server stopped once the file was in its place, and before the upload was forgotten.
    [Fact]
    public async Task PurgeExpired_WhenTheFileOfAnUploadIsGone_FreesItsPlaceAtOnce()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        await PartAsync(client, await BeginAsync(client, "published", 5), 0, "hello");
        File.Delete(Waiting(factory).Single());
        var begun = await BeginAsync(client, "begun", 5);
        using var scope = factory.Services.CreateScope();

        await scope.ServiceProvider.GetRequiredService<PartialUploadStore>().PurgeExpiredAsync(Token);

        (await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().PartialUploads.Select(upload => upload.Id).ToListAsync(Token)).Should().Equal(begun);
    }

    // What waits takes room on the disk as any other file does.
    [Fact]
    public async Task Upload_WhenAnUnfinishedOneFillsTheQuota_IsRefusedUntilItIsGivenUp()
    {
        using var factory = WithQuota(10);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var id = await BeginAsync(client, "film.mkv", 8);
        await PartAsync(client, id, 0, "12345678");

        using var refused = await PutAsync(client, "other", "abc");
        using var usage = await ana.Api.Client.GetAsync("/api/account/storage", Token);
        using var givenUp = await client.DeleteAsync($"/dav-sync/uploads/{id}", Token);
        using var accepted = await PutAsync(client, "other", "abc");

        refused.StatusCode.Should().Be(HttpStatusCode.InsufficientStorage);
        (await usage.ReadJsonAsync(Token)).GetProperty("usedBytes").GetInt64().Should().Be(8);
        givenUp.StatusCode.Should().Be(HttpStatusCode.NoContent);
        accepted.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Part_WhenOtherFilesUsedTheQuotaMeanwhile_IsRefusedAndKeepsTheOthers()
    {
        using var factory = WithQuota(10);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var id = await BeginAsync(client, "film.mkv", 8);
        await PartAsync(client, id, 0, "1234");
        (await PutAsync(client, "other", "abcde")).Dispose();

        var refused = await PartAsync(client, id, 4, "5678");
        var state = await StateAsync(client, id);
        (await client.DeleteAsync("/dav/other", Token)).Dispose();
        (await ana.Api.DeleteAsync("/api/trash", Token)).Dispose();
        var accepted = await PartAsync(client, id, 4, "5678");
        using var published = await PublishAsync(client, id);

        refused.Status.Should().Be(HttpStatusCode.InsufficientStorage);
        state.Should().Be((HttpStatusCode.OK, 4));
        accepted.Should().Be((HttpStatusCode.OK, 8));
        published.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    // Its own parts are counted once, and the file it replaces makes room for it.
    [Fact]
    public async Task Publish_WhenTheFileJustFitsInTheQuota_IsAccepted()
    {
        using var factory = WithQuota(10);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var first = await BeginAsync(client, "film.mkv", 10);
        await PartAsync(client, first, 0, "1234567890");

        using var published = await PublishAsync(client, first);
        var second = await BeginAsync(client, "film.mkv", 10);
        var part = await PartAsync(client, second, 0, "0987654321");

        published.StatusCode.Should().Be(HttpStatusCode.NoContent);
        part.Should().Be((HttpStatusCode.OK, 10));
    }

    // Each upload may use the size of the file it replaces, but not once more for every other one that waits.
    [Fact]
    public async Task Part_WhenSeveralUploadsReplaceTheSameFile_CountsItsSizeOnce()
    {
        using var factory = WithQuota(10);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        (await PutAsync(client, "film.mkv", "12345")).Dispose();
        var first = await BeginAsync(client, "film.mkv", 5);
        var second = await BeginAsync(client, "film.mkv", 5);
        (await PutAsync(client, "other", "abcde")).Dispose();

        var accepted = await PartAsync(client, first, 0, "54321");
        var refused = await PartAsync(client, second, 0, "11111");

        accepted.Status.Should().Be(HttpStatusCode.OK);
        refused.Status.Should().Be(HttpStatusCode.InsufficientStorage);
    }

    [Fact]
    public async Task Upload_WhenTheAccountIsOverItsLimit_MayStillReplaceAFileByASmallerOne()
    {
        using var factory = WithQuota(10);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        (await PutAsync(client, "film.mkv", "12345678")).Dispose();
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().Users.Where(user => user.Id == ana.UserId)
                .ExecuteUpdateAsync(update => update.SetProperty(user => user.QuotaBytes, 4), Token);
        }

        var id = await BeginAsync(client, "film.mkv", 6);
        var part = await PartAsync(client, id, 0, "654321");
        using var published = await PublishAsync(client, id);

        part.Should().Be((HttpStatusCode.OK, 6));
        published.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    private static TidholdServerFactory WithQuota(int bytes) =>
        new(settings: new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Quotas:DefaultBytes"] = bytes.ToString(CultureInfo.InvariantCulture) });

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, string name, string text) =>
        client.PutAsync("/dav/" + name, new StringContent(text), Token);

    [Fact]
    public async Task Begin_WhenTooManyUploadsWait_IsRefusedUntilOneIsGivenUp()
    {
        using var factory = new TidholdServerFactory(settings: new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Sync:MaximumPendingUploads"] = "1" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var id = await BeginAsync(client, "a", 5);
        await PartAsync(client, id, 0, "hel");

        using var refused = await client.PostAsync("/dav-sync/uploads?path=b&size=5", content: null, Token);
        using var givenUp = await client.DeleteAsync($"/dav-sync/uploads/{id}", Token);
        using var accepted = await client.PostAsync("/dav-sync/uploads?path=b&size=5", content: null, Token);

        refused.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        givenUp.StatusCode.Should().Be(HttpStatusCode.NoContent);
        accepted.StatusCode.Should().Be(HttpStatusCode.Created);
        Waiting(factory).Should().BeEmpty();
    }

    [Fact]
    public async Task State_WhenTheHomeIsOnAnotherDiskNow_FreesThePlaceOfTheUpload()
    {
        using var factory = new TidholdServerFactory(settings: new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Sync:MaximumPendingUploads"] = "1" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var id = await BeginAsync(client, "a", 5);
        using (var scope = factory.Services.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
            var other = new StorageLocation { Id = Guid.NewGuid(), Name = "Old disk", RootPath = Path.Combine(factory.DataDirectory, "old-disk"), CreatedAt = DateTimeOffset.UtcNow };
            database.StorageLocations.Add(other);
            await database.SaveChangesAsync(Token);
            await database.PartialUploads.Where(upload => upload.Id == id).ExecuteUpdateAsync(setters => setters.SetProperty(upload => upload.LocationId, other.Id), Token);
        }

        using var gone = await client.GetAsync($"/dav-sync/uploads/{id}", Token);
        using var next = await client.PostAsync("/dav-sync/uploads?path=b&size=5", content: null, Token);

        gone.StatusCode.Should().Be(HttpStatusCode.Gone);
        next.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task EveryRoute_WithThePasswordOfSomeoneElseOrOfAnotherFolder_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Vault");
        using var hers = await DeviceAsync(factory, ana, "ana", "PC");
        using var his = await DeviceAsync(factory, bob, "bob", "PC");
        using var limited = await FolderDeviceAsync(factory, ana, "ana", "Vault");
        var id = await BeginAsync(hers, "film.mkv", 5);

        foreach (var client in new[] { his, limited })
        {
            (await StateAsync(client, id)).Status.Should().Be(HttpStatusCode.NotFound);
            (await PartAsync(client, id, 0, "hello")).Status.Should().Be(HttpStatusCode.NotFound);
            using var published = await PublishAsync(client, id);
            using var givenUp = await client.DeleteAsync($"/dav-sync/uploads/{id}", Token);
            published.StatusCode.Should().Be(HttpStatusCode.NotFound);
            givenUp.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        (await StateAsync(hers, id)).Should().Be((HttpStatusCode.OK, 0));
    }

    [Fact]
    public async Task PurgeExpired_WhenAnUploadWasLeftAlone_DeletesItAndKeepsTheOthers()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        var old = await BeginAsync(client, "old", 5);
        var recent = await BeginAsync(client, "recent", 5);
        await PartAsync(client, old, 0, "hel");
        await PartAsync(client, recent, 0, "hel");

        using (var scope = factory.Services.CreateScope())
        {
            var longAgo = DateTimeOffset.UtcNow.AddYears(-1);
            await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().PartialUploads
                .Where(upload => upload.Id == old)
                .ExecuteUpdateAsync(update => update.SetProperty(upload => upload.UpdatedAt, longAgo), Token);
            await scope.ServiceProvider.GetRequiredService<PartialUploadStore>().PurgeExpiredAsync(Token);
        }

        (await StateAsync(client, old)).Status.Should().Be(HttpStatusCode.NotFound);
        (await StateAsync(client, recent)).Should().Be((HttpStatusCode.OK, 3));
        Waiting(factory).Should().ContainSingle();
    }

    private static string[] Waiting(TidholdServerFactory factory) =>
        [.. Directory.EnumerateFiles(factory.DataDirectory, "*.resume", SearchOption.AllDirectories)];

    // Its parts would be thrown away if the program took this for a refusal of the name.
    [Fact]
    public async Task Publish_WhenTheOldFileIsBeingRead_KeepsThePartsForAnotherTry()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to replace a file that is open.");
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        (await ana.UploadAsync("film.mkv")).Dispose();
        var id = await BeginAsync(client, "film.mkv", 5);
        await PartAsync(client, id, 0, "hello");
        HttpStatusCode refused;
        await using (new FileStream(OnDisk(factory, "film.mkv"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            using var first = await PublishAsync(client, id);
            refused = first.StatusCode;
        }

        using var second = await PublishAsync(client, id);

        refused.Should().Be(HttpStatusCode.Locked);
        second.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    // The share of a former file of this name makes the upload wait after it saw that the name is free.
    [Fact]
    public async Task Put_WhenAFileTakesTheFreeNameMeanwhile_LeavesItInPlace()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        (await ana.UploadAsync("new.txt")).Dispose();
        await ana.ShareAsync("new.txt");
        var file = OnDisk(factory, "new.txt");
        File.Delete(file);
        await using var scope = factory.Services.CreateAsyncScope();
        Task<HttpResponseMessage> upload;
        using (await scope.ServiceProvider.GetRequiredService<HomePathFollower>().HoldAsync(ana.UserId, Token))
        {
            var request = new HttpRequestMessage(HttpMethod.Put, "/dav/new.txt") { Content = new StringContent("from the computer") };
            request.Headers.TryAddWithoutValidation("If-None-Match", "*");
            upload = client.SendAsync(request, Token);
            await Task.Delay(TimeSpan.FromSeconds(1), Token);
            await File.WriteAllTextAsync(file, "from the site", Token);
        }

        using var response = await upload;

        response.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        (await File.ReadAllTextAsync(file, Token)).Should().Be("from the site");
    }

    // While a replace moves the old content aside, a disk without hard links shows its name free for a moment.
    [Fact]
    public async Task Upload_WhenTheFileIsBeingReplaced_WaitsEvenIfItReplacesNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await using var scope = factory.Services.CreateAsyncScope();
        Task<HttpResponseMessage> upload;
        bool waited;
        using (await scope.ServiceProvider.GetRequiredService<FileVersionStore>().HoldAsync(ana.UserId, "new.txt", Token))
        {
            upload = ana.UploadAsync("new.txt");
            waited = await Task.WhenAny(upload, Task.Delay(TimeSpan.FromSeconds(1), Token)) != upload;
        }

        using var response = await upload;

        waited.Should().BeTrue();
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    // A folder moved or deleted between the last checks and the arrival of the file would receive it under its old name.
    [Fact]
    public async Task Upload_WhenTheHomeIsBeingChanged_WaitsForItsEnd()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await using var scope = factory.Services.CreateAsyncScope();
        Task<HttpResponseMessage> upload;
        bool waited;
        using (await scope.ServiceProvider.GetRequiredService<HomePathFollower>().HoldAsync(ana.UserId, Token))
        {
            upload = ana.UploadAsync("new.txt");
            waited = await Task.WhenAny(upload, Task.Delay(TimeSpan.FromSeconds(1), Token)) != upload;
        }

        using var response = await upload;

        waited.Should().BeTrue();
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    // Held bytes are only seen from what another upload would have left.
    private static async Task UntilHeldAsync(TidholdServerFactory factory, long bytes)
    {
        using var scope = factory.Services.CreateScope();
        var owner = await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().Users.Where(user => user.UserName == "ana").Select(user => user.Id).SingleAsync(Token);
        var cache = factory.Services.GetRequiredService<StorageUsageCache>();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            using (var probe = cache.Reserve(owner, 1000, 0))
            {
                if (probe.RemainingBytes == 1000 - bytes)
                {
                    return;
                }
            }

            await Task.Delay(20, limit.Token);
        }
    }

    private static async Task<HttpStatusCode> SendHeldAsync(HttpClient client, Guid id, HeldContent content)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/dav-sync/uploads/{id}?offset=0") { Content = content };
        request.Headers.Add("Tidhold-Sha256", Convert.ToBase64String(SHA256.HashData(content.Bytes)));
        using var response = await client.SendAsync(request, Token);
        return response.StatusCode;
    }

    /// <summary>A body that only leaves once it is told to.</summary>
    private sealed class HeldContent(byte[] bytes, Task goOn) : HttpContent
    {
        public byte[] Bytes => bytes;

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await stream.FlushAsync();
            await goOn;
            await stream.WriteAsync(bytes);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = bytes.Length;
            return true;
        }
    }

    private static string OnDisk(TidholdServerFactory factory, string name) => Directory.EnumerateFiles(factory.DataDirectory, name, SearchOption.AllDirectories).Single();

    private static async Task<Guid> BeginAsync(HttpClient client, string path, long size)
    {
        using var response = await client.PostAsync($"/dav-sync/uploads?path={Uri.EscapeDataString(path)}&size={size}", content: null, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.ReadJsonAsync(Token)).GetProperty("id").GetGuid();
    }

    private static async Task<(HttpStatusCode Status, long Received)> PartAsync(HttpClient client, Guid id, long offset, string text, string? digestOf = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/dav-sync/uploads/{id}?offset={offset}") { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(text)) };
        request.Headers.Add("Tidhold-Sha256", Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(digestOf ?? text))));
        using var response = await client.SendAsync(request, Token);
        return (response.StatusCode, await ReceivedAsync(response));
    }

    private static async Task<(HttpStatusCode Status, long Received)> StateAsync(HttpClient client, Guid id)
    {
        using var response = await client.GetAsync($"/dav-sync/uploads/{id}", Token);
        return (response.StatusCode, await ReceivedAsync(response));
    }

    private static async Task<long> ReceivedAsync(HttpResponseMessage response)
    {
        var body = await response.ReadJsonAsync(Token);
        return body.ValueKind == JsonValueKind.Object && body.TryGetProperty("received", out var received) ? received.GetInt64() : -1;
    }

    private static Task<HttpResponseMessage> PublishAsync(HttpClient client, Guid id, Action<HttpRequestMessage>? prepare = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/dav-sync/uploads/{id}/publish");
        prepare?.Invoke(request);
        return client.SendAsync(request, Token);
    }
}
