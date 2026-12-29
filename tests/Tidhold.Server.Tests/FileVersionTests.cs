using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

/// <summary>A replaced file keeps its previous contents as versions, listed and restored from the file (ADR 0028).</summary>
public sealed class FileVersionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Settings(params (string Key, string Value)[] values) =>
        values.ToDictionary(value => value.Key, value => value.Value, StringComparer.Ordinal);

    [Fact]
    public async Task Upload_WhenItReplacesAFile_KeepsThePreviousContentAsAVersion()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("notes.txt", [1]);

        await ReplaceAsync(ana, "notes.txt", [2, 2]);
        var versions = await VersionsAsync(ana, "notes.txt");

        var version = versions.GetProperty("versions").EnumerateArray().Should().ContainSingle().Subject;
        version.GetProperty("size").GetInt64().Should().Be(1);
        version.GetProperty("replacedBy").GetString().Should().Be("ana");
        versions.GetProperty("retentionDays").GetInt32().Should().Be(30);
        (await VersionContentAsync(ana, "notes.txt", version.GetProperty("id").GetGuid())).Should().Equal(1);
        (await ContentAsync(ana, "notes.txt")).Should().Equal(2, 2);
    }

    [Theory]
    [InlineData("path AND 1=1")]
    [InlineData("path' OR '1'='1")]
    [InlineData("path' UNION SELECT 1 --")]
    public async Task List_WhenTheNameLooksLikeSql_AnswersForTheFileOfThatExactName(string name)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("path", [1]);
        await ReplaceAsync(ana, "path", [2, 2]);
        var address = $"/api/files/versions?path={Uri.EscapeDataString(name)}";

        using var absent = await ana.Api.Client.GetAsync(address, Token);
        await ana.UploadFileAsync(name, [3]);

        absent.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await VersionsAsync(ana, name)).GetProperty("versions").EnumerateArray().Should().BeEmpty("only the file named path has one");
    }

    [Fact]
    public async Task KeepAsync_BeforeTheNewContentComes_LeavesTheFileInItsPlace()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("notes.txt", [1]);
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        var home = await database.UserHomes.SingleAsync(entry => entry.UserId == ana.UserId, Token);
        var location = await database.StorageLocations.SingleAsync(entry => entry.Id == home.LocationId, Token);
        var root = Path.Combine(location.RootPath, home.Folder);
        var grant = new FileAccessGrant(ana.UserId, ana.UserId, string.Empty, SpaceAccess.Write, location.Id, location.RootPath, root, Path.Combine(root, "notes.txt"));
        using var room = await scope.ServiceProvider.GetRequiredService<StorageQuotaService>().ReserveAsync(ana.UserId, 1, Token);

        await scope.ServiceProvider.GetRequiredService<FileVersionStore>().KeepAsync(grant, "notes.txt", "ana", room, 1, Token);

        // A power cut here must not leave the folder without the file.
        (await File.ReadAllBytesAsync(grant.FullPath, Token)).Should().Equal(1);
        (await VersionContentAsync(ana, "notes.txt", await OnlyVersionIdAsync(ana, "notes.txt"))).Should().Equal(1);
    }

    [Fact]
    public async Task Restore_WhenAVersionIsRestored_SwapsItWithTheCurrentContent()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("notes.txt", [1]);
        await ReplaceAsync(ana, "notes.txt", [2, 2]);
        var first = await OnlyVersionIdAsync(ana, "notes.txt");

        using var restore = await ana.Api.PostAsync($"/api/files/versions/{first}/restore?path=notes.txt", new { }, Token);

        restore.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ContentAsync(ana, "notes.txt")).Should().Equal(1);
        var kept = (await VersionsAsync(ana, "notes.txt")).GetProperty("versions").EnumerateArray().Should().ContainSingle().Subject;
        (await VersionContentAsync(ana, "notes.txt", kept.GetProperty("id").GetGuid())).Should().Equal(2, 2);
    }

    [Fact]
    public async Task Upload_WhenTheMostVersionsPerFileAreKept_DeletesTheOldest()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Versions:MaximumPerFile", "2")));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("notes.txt", [1]);

        await ReplaceAsync(ana, "notes.txt", [2]);
        await ReplaceAsync(ana, "notes.txt", [3]);
        await ReplaceAsync(ana, "notes.txt", [4]);
        var contents = new List<byte[]>();
        foreach (var version in (await VersionsAsync(ana, "notes.txt")).GetProperty("versions").EnumerateArray())
        {
            contents.Add(await VersionContentAsync(ana, "notes.txt", version.GetProperty("id").GetGuid()));
        }

        contents.Should().HaveCount(2);
        contents[0].Should().Equal(3);
        contents[1].Should().Equal(2);
    }

    [Fact]
    public async Task Upload_WhenVersionsAreSwitchedOff_KeepsNoVersion()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Versions:Enabled", "false")));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("notes.txt", [1]);

        await ReplaceAsync(ana, "notes.txt", [2]);

        (await VersionsAsync(ana, "notes.txt")).GetProperty("versions").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Upload_WhenTheVersionDoesNotFitTheQuota_ReplacesTheFileWithoutAVersion()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Quotas:DefaultBytes", "5")));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("notes.txt", [1, 1, 1]);

        await ReplaceAsync(ana, "notes.txt", [2, 2, 2]);

        (await VersionsAsync(ana, "notes.txt")).GetProperty("versions").GetArrayLength().Should().Be(0);
        (await ana.GetJsonAsync("/api/account/storage")).GetProperty("usedBytes").GetInt64().Should().Be(3);
    }

    [Fact]
    public async Task Delete_WhenAFileWithVersionsIsDeleted_LeavesNoVersionToANewFileOfThatName()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("notes.txt", [1]);
        await ReplaceAsync(ana, "notes.txt", [2]);

        (await ana.DeleteAsync("notes.txt")).Dispose();
        await ana.UploadFileAsync("notes.txt", [3]);

        (await VersionsAsync(ana, "notes.txt")).GetProperty("versions").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Restore_WhenTheQuotaHoldsJustTheFileAndItsVersion_Succeeds()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Quotas:DefaultBytes", "6")));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("notes.txt", [1, 1, 1]);
        await ReplaceAsync(ana, "notes.txt", [2, 2, 2]);
        var id = await OnlyVersionIdAsync(ana, "notes.txt");

        using var restored = await ana.Api.PostAsync($"/api/files/versions/{id}/restore?path=notes.txt", new { }, Token);

        restored.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ContentAsync(ana, "notes.txt")).Should().Equal(1, 1, 1);
    }

    [Fact]
    public async Task Storage_WhenAFileHasVersions_CountsThemInTheUsage()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Quotas:DefaultBytes", "100")));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("notes.txt", [1, 1, 1]);

        await ReplaceAsync(ana, "notes.txt", [2, 2]);

        (await ana.GetJsonAsync("/api/account/storage")).GetProperty("usedBytes").GetInt64().Should().Be(5);
    }

    [Fact]
    public async Task Move_WhenAFileWithVersionsIsRenamed_KeepsItsVersions()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("notes.txt", [1]);
        await ReplaceAsync(ana, "notes.txt", [2]);

        (await ana.MoveAsync("notes.txt", "plan.txt")).Dispose();

        (await VersionsAsync(ana, "plan.txt")).GetProperty("versions").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Upload_WhenAWriterReplacesAFileOfAShare_KeepsTheVersionForTheOwner()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Family");
        await ana.UploadFileAsync("Family/list.txt", [1]);
        var share = await ana.ShareAsync("Family");
        (await ana.GrantAsync(share, "user", bob.UserId, "write")).Dispose();

        using (var replace = await bob.Api.SendContentAsync(HttpMethod.Put, $"/api/files/content?path=list.txt&overwrite=true&share={share}", new ByteArrayContent([2]), Token))
        {
            replace.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        var version = (await VersionsAsync(ana, "Family/list.txt")).GetProperty("versions").EnumerateArray().Should().ContainSingle().Subject;
        version.GetProperty("replacedBy").GetString().Should().Be("bob");
        (await bob.GetJsonAsync($"/api/files/versions?path=list.txt&share={share}")).GetProperty("versions").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Restore_WhenTheUserMayOnlyRead_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Family");
        await ana.UploadFileAsync("Family/list.txt", [1]);
        await ReplaceAsync(ana, "Family/list.txt", [2]);
        var share = await ana.ShareAsync("Family");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();
        var id = await OnlyVersionIdAsync(ana, "Family/list.txt");

        using var restore = await bob.Api.PostAsync($"/api/files/versions/{id}/restore?path=list.txt&share={share}", new { }, Token);

        restore.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ContentAsync(ana, "Family/list.txt")).Should().Equal(2);
    }

    [Fact]
    public async Task VersionContent_WhenTheVersionBelongsToAnotherFile_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.UploadFileAsync("secret.txt", [9]);
        await ReplaceAsync(ana, "secret.txt", [8]);
        await bob.UploadFileAsync("mine.txt", [1]);
        var id = await OnlyVersionIdAsync(ana, "secret.txt");

        using var read = await bob.Api.Client.GetAsync(new Uri($"/api/files/versions/{id}/content?path=mine.txt", UriKind.Relative), Token);
        using var ownOtherFile = await ana.Api.Client.GetAsync(new Uri($"/api/files/versions/{id}/content?path=other.txt", UriKind.Relative), Token);

        read.StatusCode.Should().Be(HttpStatusCode.NotFound);
        ownOtherFile.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_WhenAVersionIsDeleted_RemovesIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("notes.txt", [1]);
        await ReplaceAsync(ana, "notes.txt", [2]);
        var id = await OnlyVersionIdAsync(ana, "notes.txt");

        using var delete = await ana.Api.DeleteAsync($"/api/files/versions/{id}?path=notes.txt", Token);

        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await VersionsAsync(ana, "notes.txt")).GetProperty("versions").GetArrayLength().Should().Be(0);
        Directory.EnumerateDirectories(TrashStore.OwnerFolderOf(Path.Combine(factory.DataDirectory, "files"), ana.UserId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Purge_WhenTheRetentionHasPassed_DeletesTheVersion()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));
        using var factory = new TidholdServerFactory(configureServices: services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("notes.txt", [1]);
        await ReplaceAsync(ana, "notes.txt", [2]);
        clock.Advance(TimeSpan.FromDays(31));

        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<TrashPurger>().PurgeExpiredAsync(Token);

        (await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().FileVersions.CountAsync(Token)).Should().Be(0);
    }

    [Fact]
    public async Task RemoveLeftovers_WhenAFileHasVersions_KeepsThem()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("notes.txt", [1]);
        await ReplaceAsync(ana, "notes.txt", [2]);

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<TrashPurger>().RemoveLeftoversAsync(Token);
        }

        (await VersionContentAsync(ana, "notes.txt", await OnlyVersionIdAsync(ana, "notes.txt"))).Should().Equal(1);
    }

    private static async Task ReplaceAsync(ShareTestSession session, string path, byte[] content)
    {
        using var response = await session.Api.SendContentAsync(HttpMethod.Put, $"/api/files/content?path={Uri.EscapeDataString(path)}&overwrite=true", new ByteArrayContent(content), Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    private static Task<JsonElement> VersionsAsync(ShareTestSession session, string path) =>
        session.GetJsonAsync($"/api/files/versions?path={Uri.EscapeDataString(path)}");

    private static async Task<Guid> OnlyVersionIdAsync(ShareTestSession session, string path) =>
        (await VersionsAsync(session, path)).GetProperty("versions").EnumerateArray().Should().ContainSingle().Subject.GetProperty("id").GetGuid();

    private static async Task<byte[]> VersionContentAsync(ShareTestSession session, string path, Guid id)
    {
        using var response = await session.Api.Client.GetAsync(new Uri($"/api/files/versions/{id}/content?path={Uri.EscapeDataString(path)}", UriKind.Relative), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadAsByteArrayAsync(Token);
    }

    private static async Task<byte[]> ContentAsync(ShareTestSession session, string path)
    {
        using var response = await session.DownloadAsync(path);
        return await response.Content.ReadAsByteArrayAsync(Token);
    }
}
