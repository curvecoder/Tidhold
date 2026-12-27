using System.Net;
using System.Text;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>A share of one file (ADR 0066): it opens that file, and shows nothing of the folder around it.</summary>
public sealed class SingleFileShareTests
{
    private const string Neighbour = "neighbour.txt";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_OfTheShare_ShowsTheFileAlone()
    {
        using var family = await StartAsync("read");

        (await family.Bob.NamesAsync(string.Empty, family.Share)).Should().Equal("plan.txt");
        var incoming = (await family.Bob.GetJsonAsync("/api/shares/incoming"))[0];
        incoming.GetProperty("name").GetString().Should().Be("plan.txt");
        incoming.GetProperty("isFile").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Share_OfAFileAtTheTopOfTheHome_ShowsTheFileAlone()
    {
        using var family = await StartAsync("read");
        (await family.Ana.UploadAsync("top.txt")).Dispose();
        var share = await family.Ana.ShareAsync("top.txt");
        (await family.Ana.GrantAsync(share, "user", family.Bob.UserId, "read")).Dispose();

        (await family.Bob.NamesAsync(string.Empty, share)).Should().Equal("top.txt");
        using var other = await family.Bob.DownloadAsync("Work/" + Neighbour, share);
        other.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Download_OfTheSharedFile_ReturnsIt()
    {
        using var family = await StartAsync("read");

        using var response = await family.Bob.DownloadAsync("plan.txt", family.Share);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsByteArrayAsync(Token)).Should().Equal(1, 2, 3);
    }

    [Theory]
    [InlineData("read")]
    [InlineData("manage")]
    public async Task AnyRequest_ForAnotherPath_AnswersTheSameWhetherItExistsOrNot(string right)
    {
        using var family = await StartAsync(right);

        foreach (var address in new[]
        {
            "/api/files/content?path={0}", "/api/files/list?path={0}", "/api/files/archive?path={0}", "/api/files/versions?path={0}",
            "/api/files/thumbnail?path={0}", "/api/files/preview?path={0}", "/api/files/media?path={0}",
        })
        {
            var answers = new List<string>();
            foreach (var path in new[] { Neighbour, "inside", "absent.txt" })
            {
                using var response = await family.Bob.Api.Client.GetAsync(
                    new Uri(string.Format(System.Globalization.CultureInfo.InvariantCulture, address, path) + $"&share={family.Share}", UriKind.Relative), Token);
                var problem = await response.ReadJsonAsync(Token);
                response.StatusCode.Should().Be(HttpStatusCode.NotFound, address);
                answers.Add($"{problem.GetProperty("title")} {(problem.TryGetProperty("detail", out var detail) ? detail.GetString() : string.Empty)}");
            }

            answers.Distinct(StringComparer.Ordinal).Should().ContainSingle(address);
        }
    }

    [Fact]
    public async Task Archive_OfTheShare_IsRefused()
    {
        using var family = await StartAsync("read");

        using var response = await family.Bob.Api.Client.GetAsync(new Uri($"/api/files/archive?path=&share={family.Share}", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Search_InAShareOfOneFile_FindsTheFileAndNothingAroundIt()
    {
        using var family = await StartAsync("read");

        var found = (await family.Bob.GetJsonAsync("/api/files/search?q=txt")).GetProperty("results").EnumerateArray().ToList();

        found.Select(result => result.GetProperty("path").GetString()).Should().Equal("plan.txt");
        found[0].GetProperty("share").GetGuid().Should().Be(family.Share);
    }

    [Fact]
    public async Task Upload_WithTheRightToWrite_ReplacesTheContentAndKeepsAVersion()
    {
        using var family = await StartAsync("write");

        using var response = await SaveAsync(family.Bob, "plan.txt", family.Share, "changed by bob");

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Token));
        using var read = await family.Ana.DownloadAsync("Work/plan.txt");
        (await read.Content.ReadAsStringAsync(Token)).Should().Be("changed by bob");
        (await family.Bob.GetJsonAsync($"/api/files/versions?path=plan.txt&share={family.Share}")).GetProperty("versions").GetArrayLength().Should().Be(1);
        (await family.Bob.NamesAsync(string.Empty, family.Share)).Should().Equal("plan.txt");
    }

    [Fact]
    public async Task Upload_WithTheRightToReadOnly_IsRefused()
    {
        using var family = await StartAsync("read");

        using var response = await SaveAsync(family.Bob, "plan.txt", family.Share, "changed");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("write")]
    [InlineData("manage")]
    public async Task Changes_AroundOrToTheFileItself_AreRefused(string right)
    {
        using var family = await StartAsync(right);
        var share = family.Share;

        using var added = await family.Bob.UploadAsync("new.txt", share);
        using var folder = await family.Bob.Api.PostAsync($"/api/files/folders?share={share}", new { path = "new" }, Token);
        using var renamed = await family.Bob.MoveAsync("plan.txt", "other.txt", share);
        using var taken = await family.Bob.MoveAsync(Neighbour, "plan.txt", share);
        using var deleted = await family.Bob.DeleteAsync("plan.txt", share);
        using var neighbour = await family.Bob.DeleteAsync(Neighbour, share);

        new[] { added, folder, renamed, taken, neighbour }.Should().OnlyContain(response => response.StatusCode == HttpStatusCode.NotFound || response.StatusCode == HttpStatusCode.Forbidden);
        deleted.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await family.Ana.NamesAsync("Work")).Should().Equal("inside", Neighbour, "plan.txt");
    }

    [Fact]
    public async Task Upload_AfterTheFileIsGone_CreatesNothing()
    {
        using var family = await StartAsync("write");
        File.Delete(family.PathOnDisk("plan.txt"));

        using var saved = await SaveAsync(family.Bob, "plan.txt", family.Share, "back again");
        using var listed = await family.Bob.ListAsync(string.Empty, family.Share);

        saved.StatusCode.Should().Be(HttpStatusCode.NotFound);
        listed.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await family.Ana.NamesAsync("Work")).Should().NotContain("plan.txt");
    }

    [Fact]
    public async Task Share_OfAFileRemovedOutsideTidhold_IsNotGivenToTheNextFileOfThatName()
    {
        using var family = await StartAsync("read");
        File.Delete(family.PathOnDisk("plan.txt"));
        (await family.Ana.UploadAsync("Work/plan.txt")).StatusCode.Should().Be(HttpStatusCode.Created);

        using var response = await family.Bob.DownloadAsync("plan.txt", family.Share);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await family.Ana.GetJsonAsync("/api/shares")).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Share_WhenAFolderTookThePlaceOfTheFile_OpensNothing()
    {
        using var family = await StartAsync("read");
        File.Delete(family.PathOnDisk("plan.txt"));
        Directory.CreateDirectory(family.PathOnDisk("plan.txt"));

        using var listed = await family.Bob.ListAsync("plan.txt", family.Share);
        using var root = await family.Bob.ListAsync(string.Empty, family.Share);

        listed.StatusCode.Should().Be(HttpStatusCode.NotFound);
        root.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Move_ByTheOwner_KeepsTheShareOnTheFile()
    {
        using var family = await StartAsync("read");
        (await family.Ana.MoveAsync("Work/plan.txt", "Work/inside/renamed.txt")).StatusCode.Should().Be(HttpStatusCode.OK);

        (await family.Bob.NamesAsync(string.Empty, family.Share)).Should().Equal("renamed.txt");
        using var old = await family.Bob.DownloadAsync("plan.txt", family.Share);
        old.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_ByTheOwner_RemovesTheShare()
    {
        using var family = await StartAsync("read");
        (await family.Ana.DeleteAsync("Work/plan.txt")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await family.Bob.GetJsonAsync("/api/shares/incoming")).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Propfind_OfAShareOfOneFile_ShowsAFolderThatHoldsItAlone()
    {
        using var family = await StartAsync("write");
        using var client = await DeviceAsync(family.Factory, family.Bob, "bob", "Laptop");
        const string folder = "/dav-shares/plan.txt%20(ana)";

        using var shares = await client.SendAsync(Propfind("/dav-shares/", "1"), Token);
        using var listed = await client.SendAsync(Propfind(folder + "/", "1"), Token);
        using var read = await client.GetAsync(new Uri(folder + "/plan.txt", UriKind.Relative), Token);
        using var other = await client.GetAsync(new Uri($"{folder}/{Neighbour}", UriKind.Relative), Token);
        using var deleted = await client.DeleteAsync(new Uri(folder + "/plan.txt", UriKind.Relative), Token);

        (await MultistatusAsync(shares)).Should().HaveCount(2);
        var entries = await MultistatusAsync(listed);
        entries.Should().HaveCount(2);
        entries[1].Href.Should().EndWith("/plan.txt");
        (await listed.Content.ReadAsStringAsync(Token)).Should().NotContain("quota-").And.NotContain(Neighbour);
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        other.StatusCode.Should().Be(HttpStatusCode.NotFound);
        deleted.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Put_WithTheRightToWrite_SavesTheFileAndNoOther()
    {
        using var family = await StartAsync("write");
        using var client = await DeviceAsync(family.Factory, family.Bob, "bob", "Laptop");
        const string folder = "/dav-shares/plan.txt%20(ana)/";

        using var saved = await client.PutAsync(new Uri(folder + "plan.txt", UriKind.Relative), new StringContent("from a drive"), Token);
        using var other = await client.PutAsync(new Uri(folder + "plan.txt.tmp", UriKind.Relative), new StringContent("temporary"), Token);

        saved.StatusCode.Should().Be(HttpStatusCode.NoContent);
        other.IsSuccessStatusCode.Should().BeFalse();
        (await family.Ana.NamesAsync("Work")).Should().Equal("inside", Neighbour, "plan.txt");
    }

    [Fact]
    public async Task Propfind_OfAFileAtTheTopOfTheHome_TellsNeitherTheQuotaNorTheDateOfTheHome()
    {
        using var family = await StartAsync("read");
        (await family.Ana.UploadAsync("top.txt")).Dispose();
        var share = await family.Ana.ShareAsync("top.txt");
        (await family.Ana.GrantAsync(share, "user", family.Bob.UserId, "read")).Dispose();
        using var client = await DeviceAsync(family.Factory, family.Bob, "bob", "Laptop");

        using var listed = await client.SendAsync(Propfind("/dav-shares/top.txt%20(ana)/", "1"), Token);

        listed.StatusCode.Should().Be((HttpStatusCode)207);
        var text = await listed.Content.ReadAsStringAsync(Token);
        text.Should().NotContain("quota-").And.NotContain("Work");
        System.Text.RegularExpressions.Regex.Matches(text, "getlastmodified>(?<date>[^<]+)<", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1))
            .Select(match => match.Groups["date"].Value).Distinct(StringComparer.Ordinal).Should().ContainSingle();
    }

    [Theory]
    [InlineData("deleted")]
    [InlineData("renamed")]
    public async Task Upload_WhenTheOwnerPutsAnotherFileThereMeanwhile_LeavesItAlone(string change)
    {
        using var family = await StartAsync("write");
        using var body = new HeldContent(Encoding.UTF8.GetBytes("from bob"));
        var upload = family.Bob.Api.SendContentAsync(HttpMethod.Put, $"/api/files/content?path=plan.txt&overwrite=true&share={family.Share}", body, Token);
        await body.Started.WaitAsync(TimeSpan.FromSeconds(30), Token);
        using var changed = string.Equals(change, "deleted", StringComparison.Ordinal)
            ? await family.Ana.DeleteAsync("Work/plan.txt")
            : await family.Ana.MoveAsync("Work/plan.txt", "Work/kept.txt");
        changed.IsSuccessStatusCode.Should().BeTrue();
        (await family.Ana.UploadAsync("Work/plan.txt")).StatusCode.Should().Be(HttpStatusCode.Created);

        body.Release();
        using var response = await upload;

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var read = await family.Ana.DownloadAsync("Work/plan.txt");
        (await read.Content.ReadAsByteArrayAsync(Token)).Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task Upload_WhenTheRightIsTakenBackMeanwhile_IsRefused()
    {
        using var family = await StartAsync("write");
        using var body = new HeldContent(Encoding.UTF8.GetBytes("from bob"));
        var upload = family.Bob.Api.SendContentAsync(HttpMethod.Put, $"/api/files/content?path=plan.txt&overwrite=true&share={family.Share}", body, Token);
        await body.Started.WaitAsync(TimeSpan.FromSeconds(30), Token);
        (await family.Ana.GrantAsync(family.Share, "user", family.Bob.UserId, "read")).IsSuccessStatusCode.Should().BeTrue();

        body.Release();
        using var response = await upload;

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var read = await family.Ana.DownloadAsync("Work/plan.txt");
        (await read.Content.ReadAsByteArrayAsync(Token)).Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task RestoreVersion_WhenTheOwnerRenamesTheFileMeanwhile_CreatesNothingAtTheOldName()
    {
        using var family = await StartAsync("write");
        (await SaveAsync(family.Bob, "plan.txt", family.Share, "second")).Dispose();
        var version = (await family.Bob.GetJsonAsync($"/api/files/versions?path=plan.txt&share={family.Share}")).GetProperty("versions")[0].GetProperty("id").GetGuid();
        var held = await family.Factory.Services.GetRequiredService<FileReplaceGate>().EnterAsync(family.Ana.UserId, "Work/plan.txt", Token);
        var restore = family.Bob.Api.PostAsync($"/api/files/versions/{version}/restore?path=plan.txt&share={family.Share}", body: null, Token);

        // Long enough for the restore to have found the file and to wait for it.
        await Task.Delay(TimeSpan.FromSeconds(1), Token);
        (await family.Ana.MoveAsync("Work/plan.txt", "Work/renamed.txt")).StatusCode.Should().Be(HttpStatusCode.OK);
        held.Dispose();
        using var response = await restore;

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await family.Ana.NamesAsync("Work")).Should().Equal("inside", Neighbour, "renamed.txt");
    }

    [Fact]
    public async Task Propfind_WhenTheFolderAroundTheFileIsLocked_DoesNotTellIt()
    {
        using var family = await StartAsync("read");
        using var owner = await DeviceAsync(family.Factory, family.Ana, "ana", "Laptop");
        using var guest = await DeviceAsync(family.Factory, family.Bob, "bob", "Laptop");
        using var request = new HttpRequestMessage(new HttpMethod("LOCK"), new Uri("/dav/Work/", UriKind.Relative))
        {
            Content = new StringContent("<lockinfo xmlns=\"DAV:\"><lockscope><exclusive/></lockscope><locktype><write/></locktype></lockinfo>", Encoding.UTF8, "application/xml"),
        };
        request.Headers.Add("Depth", "0");
        (await owner.SendAsync(request, Token)).StatusCode.Should().Be(HttpStatusCode.OK);

        using var listed = await guest.SendAsync(Propfind("/dav-shares/plan.txt%20(ana)/", "1"), Token);

        (await listed.Content.ReadAsStringAsync(Token)).Should().NotContain("opaquelocktoken").And.NotContain("activelock");
    }

    [Fact]
    public async Task SyncTree_WhenAShareIsNamed_ListsTheFilesOfTheCallerAlone()
    {
        using var family = await StartAsync("write");
        (await family.Bob.UploadAsync("mine.txt")).Dispose();
        using var client = await DeviceAsync(family.Factory, family.Bob, "bob", "Laptop");

        using var response = await client.GetAsync(new Uri($"/dav-sync/tree?share={family.Share}", UriKind.Relative), Token);

        (await response.Content.ReadAsStringAsync(Token)).Should().Contain("mine.txt").And.NotContain("plan.txt").And.NotContain(Neighbour);
    }

    [Fact]
    public async Task Share_WhenAFileTookThePlaceOfASharedFolder_StartsWithoutTheOldGrants()
    {
        using var family = await StartAsync("read");
        var folder = await family.Ana.ShareAsync("Work/inside");
        (await family.Ana.GrantAsync(folder, "user", family.Bob.UserId, "read")).Dispose();
        Directory.Delete(family.PathOnDisk("inside"));
        await File.WriteAllTextAsync(family.PathOnDisk("inside"), "a file now", Token);

        var share = await family.Ana.ShareAsync("Work/inside");
        using var old = await family.Bob.DownloadAsync("inside", folder);
        using var fresh = await family.Bob.DownloadAsync("inside", share);

        share.Should().NotBe(folder);
        old.StatusCode.Should().Be(HttpStatusCode.NotFound);
        fresh.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DropLink_WhenAVisitorSendsAFileOfThatName_DoesNotOpenItToTheOldShare()
    {
        using var family = await StartAsync("read");
        File.Delete(family.PathOnDisk("plan.txt"));
        using var created = await family.Ana.CreateLinkAsync(new { path = "Work", expiresAt = DateTimeOffset.UtcNow.AddDays(3), drop = true });
        var token = (await created.ReadJsonAsync(Token)).GetProperty("token").GetString();
        using var visitor = PublicLinkTestClient.Visitor(family.Factory);
        using var form = new MultipartFormDataContent { { new ByteArrayContent([4, 5]), "files", "plan.txt" } };
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/s/{token}/drop", UriKind.Relative)) { Content = form };
        request.Headers.Add("Sec-Fetch-Site", "same-origin");
        (await visitor.SendAsync(request, Token)).StatusCode.Should().Be(HttpStatusCode.OK);

        using var response = await family.Bob.DownloadAsync("plan.txt", family.Share);

        (await family.Ana.NamesAsync("Work")).Should().Contain("plan.txt");
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Upload_IntoTheSharedFile_TellsItsOwnerWhoChangedIt()
    {
        using var family = await StartAsync("write");

        (await SaveAsync(family.Bob, "plan.txt", family.Share, "changed")).Dispose();

        var entry = (await family.Ana.GetJsonAsync("/api/activity")).GetProperty("entries").EnumerateArray().Should().ContainSingle().Which;
        entry.GetProperty("kind").GetString().Should().Be("file-changed");
        entry.GetProperty("target").GetString().Should().Be("Work/plan.txt");

        // The release before this one must be able to read the feed after a rollback, which keeps the database (ADR 0054).
        await using var scope = family.Factory.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().ActivityEntries.Where(row => row.RecipientId == family.Ana.UserId).Select(row => row.Kind).SingleAsync(Token))
            .Should().Be(Tidhold.Server.Activity.ActivityKind.FilesAdded);
    }

    private static Task<HttpResponseMessage> SaveAsync(ShareTestSession session, string path, Guid share, string text) =>
        session.Api.SendContentAsync(HttpMethod.Put, $"/api/files/content?path={path}&overwrite=true&share={share}", new ByteArrayContent(Encoding.UTF8.GetBytes(text)), Token);

    private static async Task<Family> StartAsync(string right)
    {
        var factory = new TidholdServerFactory();
        var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Work");
        await ana.CreateFolderAsync("Work/inside");
        (await ana.UploadAsync("Work/plan.txt")).Dispose();
        (await ana.UploadAsync("Work/" + Neighbour)).Dispose();
        var share = await ana.ShareAsync("Work/plan.txt");
        (await ana.GrantAsync(share, "user", bob.UserId, right)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        return new Family(factory, ana, bob, share);
    }

    /// <summary>A body whose first byte is sent at once and the rest when the test says so, as on a slow line.</summary>
    private sealed class HeldContent(byte[] bytes) : HttpContent
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Started => _started.Task;

        public void Release() => _released.TrySetResult();

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await stream.WriteAsync(bytes.AsMemory(0, 1));
            await stream.FlushAsync();
            _started.TrySetResult();
            await _released.Task;
            await stream.WriteAsync(bytes.AsMemory(1));
        }

        protected override bool TryComputeLength(out long length)
        {
            length = bytes.Length;
            return true;
        }
    }

    private sealed record Family(TidholdServerFactory Factory, ShareTestSession Ana, ShareTestSession Bob, Guid Share) : IDisposable
    {
        public string PathOnDisk(string name) =>
            Directory.EnumerateFileSystemEntries(Factory.DataDirectory, name, SearchOption.AllDirectories)
                .FirstOrDefault(path => string.Equals(Path.GetFileName(Path.GetDirectoryName(path)), "Work", StringComparison.Ordinal))
            ?? Path.Combine(Directory.EnumerateDirectories(Factory.DataDirectory, "Work", SearchOption.AllDirectories).First(), name);

        public void Dispose()
        {
            Ana.Dispose();
            Bob.Dispose();
            Factory.Dispose();
        }
    }
}
