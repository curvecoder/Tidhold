using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

/// <summary>Deleted entries go to their owner's trash, where they can be restored or deleted for good (ADR 0019).</summary>
public sealed class TrashTests : IDisposable
{
    private readonly DirectoryInfo disk = Directory.CreateTempSubdirectory("tidhold-disk-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Delete_WhenAFileIsDeleted_ListsItInTheTrashWithItsExpiry()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Docs");
        await ana.UploadFileAsync("Docs/report.pdf", [1, 2, 3]);

        using var delete = await ana.DeleteAsync("Docs/report.pdf");
        var trash = await TrashAsync(ana);

        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ana.NamesAsync("Docs")).Should().BeEmpty();
        trash.GetProperty("retentionDays").GetInt32().Should().Be(30);
        var item = trash.GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;
        item.GetProperty("name").GetString().Should().Be("report.pdf");
        item.GetProperty("path").GetString().Should().Be("Docs/report.pdf");
        item.GetProperty("isFolder").GetBoolean().Should().BeFalse();
        item.GetProperty("size").GetInt64().Should().Be(3);
        item.GetProperty("deletedBy").GetString().Should().Be("ana");
        (item.GetProperty("expiresAt").GetDateTimeOffset() - item.GetProperty("deletedAt").GetDateTimeOffset()).Should().Be(TimeSpan.FromDays(30));
    }

    // The list stops at a limit: a filter on what is listed would miss the older entries, the ones worth looking for.
    [Theory]
    [InlineData("first", "first.txt")]
    [InlineData("FIRST", "first.txt")]
    [InlineData("ete", "Été.txt")]
    [InlineData("docs/", "Été.txt")]
    [InlineData("/first", "first.txt")]
    [InlineData("docs", null)]
    [InlineData("theirs", null)]
    public async Task List_WhenAFilterIsGiven_SearchesTheWholeTrash(string filter, string? expected)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Trash:MaximumListedItems"] = "1" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await bob.UploadFileAsync("theirs.txt", [1]);
        (await bob.DeleteAsync("theirs.txt")).Dispose();
        await ana.CreateFolderAsync("Docs");
        foreach (var path in new[] { "first.txt", "Docs/Été.txt", "last.txt" })
        {
            await ana.UploadFileAsync(path, [1]);
            (await ana.DeleteAsync(path)).Dispose();
        }

        var trash = await ana.GetJsonAsync($"/api/trash?filter={Uri.EscapeDataString(filter)}");

        var found = string.Join(", ", trash.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString()));
        found.Should().Be(expected ?? string.Empty);
        trash.GetProperty("truncated").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task List_WhenThereIsMoreThanTheLimit_SaysSo()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Trash:MaximumListedItems"] = "1" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        foreach (var path in new[] { "first.txt", "last.txt" })
        {
            await ana.UploadFileAsync(path, [1]);
            (await ana.DeleteAsync(path)).Dispose();
        }

        var trash = await TrashAsync(ana);

        trash.GetProperty("items").EnumerateArray().Should().ContainSingle().Which.GetProperty("name").GetString().Should().Be("last.txt");
        trash.GetProperty("truncated").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task List_WhenTheFilterIsTooLong_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        using var response = await ana.Api.Client.GetAsync(new Uri($"/api/trash?filter={new string('a', 300)}", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Restore_WhenTheItemIsAFolder_PutsItBackWithItsContent()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Album");
        await ana.UploadFileAsync("Album/a.jpg", [7]);
        (await ana.DeleteAsync("Album")).Dispose();

        using var restore = await RestoreAsync(ana, await OnlyItemIdAsync(ana));
        using var download = await ana.DownloadAsync("Album/a.jpg");

        restore.StatusCode.Should().Be(HttpStatusCode.OK);
        (await restore.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("path").GetString().Should().Be("Album");
        (await download.Content.ReadAsByteArrayAsync(Token)).Should().Equal(7);
        (await TrashAsync(ana)).GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Restore_WhenTheDiskHoldsTheNameDecomposed_PutsTheFileBack()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("caf\u00e9.txt", [7]);
        (await ana.DeleteAsync("caf\u00e9.txt")).Dispose();

        // Deleted under a version before 0.11, whose names were kept as the Mac sent them (ComposedNamesUpgrade).
        var onDisk = Directory.GetFiles(TrashFolder(factory.DataDirectory, ana.UserId), "*", SearchOption.AllDirectories).Single();
        File.Move(onDisk, Path.Combine(Path.GetDirectoryName(onDisk) ?? string.Empty, "cafe\u0301.txt"));

        using var restore = await RestoreAsync(ana, await OnlyItemIdAsync(ana));
        using var download = await ana.DownloadAsync("caf\u00e9.txt");

        restore.StatusCode.Should().Be(HttpStatusCode.OK);
        (await download.Content.ReadAsByteArrayAsync(Token)).Should().Equal(7);
    }

    [Fact]
    public async Task Restore_WhenAStaleShareStillNamesItsPath_DoesNotOpenTheRestoredFolderToTheShare()
    {
        // A share whose folder left the disk without the server noticing still names its path. The folder restored there must
        // not inherit it, as a renamed or moved entry does not (ADR 0019).
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Album");
        await ana.UploadFileAsync("Album/private.jpg", [7]);
        (await ana.DeleteAsync("Album")).Dispose();
        await ana.CreateFolderAsync("Album");
        var share = await ana.ShareAsync("Album");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();
        Directory.Delete(Path.Combine(factory.DataDirectory, "files", "homes", ana.UserId.ToString("N"), "Album"));

        using var restore = await RestoreAsync(ana, await OnlyItemIdAsync(ana));
        using var seen = await bob.ListAsync(string.Empty, share);

        restore.StatusCode.Should().Be(HttpStatusCode.OK);
        seen.StatusCode.Should().NotBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Restore_WhenTheNameIsTakenAgain_AddsANumberToTheName()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("notes.txt", [1]);
        (await ana.DeleteAsync("notes.txt")).Dispose();
        await ana.UploadFileAsync("notes.txt", [2]);

        using var restore = await RestoreAsync(ana, await OnlyItemIdAsync(ana));

        (await restore.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("path").GetString().Should().Be("notes (2).txt");
        (await ana.NamesAsync(string.Empty)).Should().BeEquivalentTo("notes.txt", "notes (2).txt");
    }

    [Fact]
    public async Task Restore_WhenItsFolderWasDeletedSince_CreatesTheFolderAgain()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Work");
        await ana.UploadFileAsync("Work/plan.txt", [1]);
        (await ana.DeleteAsync("Work/plan.txt")).Dispose();
        var planId = await OnlyItemIdAsync(ana);
        (await ana.DeleteAsync("Work")).Dispose();

        using var restore = await RestoreAsync(ana, planId);

        restore.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ana.NamesAsync("Work")).Should().Equal("plan.txt");
    }

    [Fact]
    public async Task Delete_WhenAWriterOfAShareDeletes_PutsTheEntryInTheOwnersTrash()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Family");
        await ana.UploadFileAsync("Family/photo.jpg", [5]);
        var share = await ana.ShareAsync("Family");
        (await ana.GrantAsync(share, "user", bob.UserId, "write")).Dispose();

        using var delete = await bob.DeleteAsync("photo.jpg", share);
        var anaItem = (await TrashAsync(ana)).GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;

        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        anaItem.GetProperty("path").GetString().Should().Be("Family/photo.jpg");
        anaItem.GetProperty("deletedBy").GetString().Should().Be("bob");
        (await TrashAsync(bob)).GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Restore_WhenTheItemBelongsToAnotherUser_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var eve = await ShareTestSession.SignInAsync(factory, "eve");
        await ana.UploadFileAsync("secret.txt", [1]);
        (await ana.DeleteAsync("secret.txt")).Dispose();
        var id = await OnlyItemIdAsync(ana);

        using var restore = await RestoreAsync(eve, id);
        using var forget = await eve.Api.DeleteAsync($"/api/trash/{id}", Token);

        restore.StatusCode.Should().Be(HttpStatusCode.NotFound);
        forget.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await TrashAsync(ana)).GetProperty("items").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task DeleteForever_WhenAnItemIsGiven_RemovesItsFilesFromTheDisk()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("old.txt", [1]);
        (await ana.DeleteAsync("old.txt")).Dispose();
        var id = await OnlyItemIdAsync(ana);

        using var forget = await ana.Api.DeleteAsync($"/api/trash/{id}", Token);

        forget.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await TrashAsync(ana)).GetProperty("items").GetArrayLength().Should().Be(0);
        Directory.EnumerateFileSystemEntries(TrashFolder(factory.DataDirectory, ana.UserId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Empty_WhenTheTrashHoldsMoreThanItLists_RemovesThemAll()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Trash:MaximumListedItems"] = "2" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        foreach (var name in new[] { "a.txt", "b.txt", "c.txt", "d.txt", "e.txt" })
        {
            await ana.UploadFileAsync(name, [1]);
            (await ana.DeleteAsync(name)).Dispose();
        }

        using var empty = await ana.Api.DeleteAsync("/api/trash", Token);

        empty.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await TrashAsync(ana)).GetProperty("items").GetArrayLength().Should().Be(0);
        Directory.EnumerateFileSystemEntries(TrashFolder(factory.DataDirectory, ana.UserId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Empty_WhenTheTrashHoldsSeveralItems_RemovesThemAll()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("a.txt", [1]);
        await ana.UploadFileAsync("b.txt", [2]);
        (await ana.DeleteAsync("a.txt")).Dispose();
        (await ana.DeleteAsync("b.txt")).Dispose();

        using var empty = await ana.Api.DeleteAsync("/api/trash", Token);

        empty.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await TrashAsync(ana)).GetProperty("items").GetArrayLength().Should().Be(0);
        Directory.EnumerateFileSystemEntries(TrashFolder(factory.DataDirectory, ana.UserId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Purge_WhenTheRetentionHasPassed_DeletesTheItemAndKeepsTheRecentOnes()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));
        using var factory = new TidholdServerFactory(configureServices: services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("old.txt", [1]);
        await ana.UploadFileAsync("new.txt", [2]);
        (await ana.DeleteAsync("old.txt")).Dispose();
        clock.Advance(TimeSpan.FromDays(20));
        using var later = new ShareTestSession(await ApiSession.StartAsync(factory, Token), ana.UserId);
        (await later.Api.SignInAsync("ana", AccountSeeder.Password, Token)).Dispose();
        using (var deleted = await later.DeleteAsync("new.txt"))
        {
            deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        clock.Advance(TimeSpan.FromDays(11));

        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<TrashPurger>().PurgeExpiredAsync(Token);

        // Read from the database: thirty-one days later, the sign-in of the session has expired.
        var names = await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().TrashItems.Select(item => item.Name).ToListAsync(Token);
        names.Should().Equal("new.txt");
        Directory.EnumerateDirectories(TrashFolder(factory.DataDirectory, ana.UserId)).Should().ContainSingle();
    }

    [Fact]
    public async Task Restore_WhenTheHomeMovedToAnotherLocation_CopiesTheItemIntoTheNewHome()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("keep.txt", [1]);
        await ana.UploadFileAsync("gone.txt", [4, 2]);
        (await ana.DeleteAsync("gone.txt")).Dispose();
        await MoveHomeAsync(administrator, ana.UserId);

        using var restore = await RestoreAsync(ana, await OnlyItemIdAsync(ana));

        restore.StatusCode.Should().Be(HttpStatusCode.OK);
        (await File.ReadAllBytesAsync(Path.Combine(disk.FullName, "homes", ana.UserId.ToString("N"), "gone.txt"), Token)).Should().Equal(4, 2);
        Directory.EnumerateFileSystemEntries(TrashFolder(factory.DataDirectory, ana.UserId)).Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveLocation_WhenItStillHoldsTrash_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var first = (await administrator.Client.GetFromJsonAsync<JsonElement>("/api/admin/storage-locations", Token))
            .EnumerateArray().Single().GetProperty("id").GetGuid();
        await ana.UploadFileAsync("gone.txt", [1]);
        var second = await MoveHomeAsync(administrator, ana.UserId);
        (await ana.DeleteAsync("gone.txt")).Dispose();
        await MoveHomeAsync(administrator, ana.UserId, first, movesDone: 2);

        using var remove = await administrator.DeleteAsync($"/api/admin/storage-locations/{second}", Token);

        remove.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await remove.Content.ReadAsStringAsync(Token)).Should().Contain("trash");
    }

    [Fact]
    public async Task RemoveLeftovers_WhenTheTrashFolderHoldsFoldersOfNoUser_KeepsThem()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("keep.txt", [1]);
        var trashRoot = Path.Combine(factory.DataDirectory, "files", TrashStore.Folder);
        var foreign = Path.Combine(trashRoot, "photos", "2024");
        var unknownOwner = Path.Combine(trashRoot, Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"));
        var leftover = Path.Combine(TrashFolder(factory.DataDirectory, ana.UserId), Guid.NewGuid().ToString("N"));
        var notAnEntry = Path.Combine(TrashFolder(factory.DataDirectory, ana.UserId), "notes");
        foreach (var folder in new[] { foreign, unknownOwner, leftover, notAnEntry })
        {
            Directory.CreateDirectory(folder);
        }

        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<TrashPurger>().RemoveLeftoversAsync(Token);

        Directory.Exists(foreign).Should().BeTrue();
        Directory.Exists(unknownOwner).Should().BeTrue();
        Directory.Exists(notAnEntry).Should().BeTrue();
        Directory.Exists(leftover).Should().BeFalse();
    }

    [Fact]
    public async Task RemoveLeftovers_WhenTheOwnerFolderIsALink_LeavesItsTargetAlone()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("keep.txt", [1]);
        var outside = Directory.CreateTempSubdirectory("tidhold-outside-").FullName;
        var victim = Path.Combine(outside, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(victim);
        var link = TrashFolder(factory.DataDirectory, ana.UserId);
        Directory.CreateDirectory(Path.GetDirectoryName(link) ?? factory.DataDirectory);
        await DirectoryLink.CreateAsync(link, outside, Token);
        try
        {
            using var scope = factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<TrashPurger>().RemoveLeftoversAsync(Token);

            Directory.Exists(victim).Should().BeTrue();
        }
        finally
        {
            Directory.Delete(link);
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public async Task Delete_WhenTheTrashFolderIsALink_Answers409AndKeepsTheFile()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("keep.txt", [1]);
        var outside = Directory.CreateTempSubdirectory("tidhold-outside-").FullName;
        var link = TrashFolder(factory.DataDirectory, ana.UserId);
        Directory.CreateDirectory(Path.GetDirectoryName(link) ?? factory.DataDirectory);
        await DirectoryLink.CreateAsync(link, outside, Token);
        try
        {
            using var delete = await ana.DeleteAsync("keep.txt");

            delete.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await ana.NamesAsync(string.Empty)).Should().Contain("keep.txt");
            Directory.EnumerateFileSystemEntries(outside).Should().BeEmpty();
        }
        finally
        {
            Directory.Delete(link);
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public async Task Delete_WhenTheFolderHoldsALink_MovesItToTheTrashWithoutFollowingTheLink()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Box");
        await ana.UploadFileAsync("Box/a.txt", [1, 2]);
        var outside = Directory.CreateTempSubdirectory("tidhold-outside-").FullName;
        await File.WriteAllBytesAsync(Path.Combine(outside, "big.bin"), new byte[1000], Token);
        var home = Path.Combine(factory.DataDirectory, "files", "homes", ana.UserId.ToString("N"));
        await DirectoryLink.CreateAsync(Path.Combine(home, "Box", "escape"), outside, Token);
        try
        {
            using var delete = await ana.DeleteAsync("Box");
            var item = (await TrashAsync(ana)).GetProperty("items").EnumerateArray().Single();
            using var empty = await ana.Api.DeleteAsync("/api/trash", Token);

            delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
            item.GetProperty("size").GetInt64().Should().Be(2);
            empty.StatusCode.Should().Be(HttpStatusCode.NoContent);
            File.Exists(Path.Combine(outside, "big.bin")).Should().BeTrue();
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public async Task Restore_WhenAShareIsNamed_Answers400AndKeepsTheItem()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("notes.txt", [1]);
        (await ana.DeleteAsync("notes.txt")).Dispose();
        var id = await OnlyItemIdAsync(ana);

        using var restore = await ana.Api.PostAsync($"/api/trash/{id}/restore?share={Guid.NewGuid()}", null, Token);

        restore.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await TrashAsync(ana)).GetProperty("items").GetArrayLength().Should().Be(1);
    }

    public void Dispose() => disk.Delete(recursive: true);

    private static string TrashFolder(string dataDirectory, Guid userId) => Path.Combine(dataDirectory, "files", TrashStore.Folder, userId.ToString("N"));

    private static async Task<JsonElement> TrashAsync(ShareTestSession session)
    {
        using var response = await session.Api.Client.GetAsync(new Uri("/api/trash", UriKind.Relative), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Token);
    }

    private static async Task<Guid> OnlyItemIdAsync(ShareTestSession session) =>
        (await TrashAsync(session)).GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid();

    private static Task<HttpResponseMessage> RestoreAsync(ShareTestSession session, Guid id) => session.Api.PostAsync($"/api/trash/{id}/restore", null, Token);

    /// <summary>Adds a location on the second test disk and moves the user's home there.</summary>
    private async Task<Guid> MoveHomeAsync(ApiSession administrator, Guid userId, Guid? target = null, int movesDone = 1)
    {
        var location = target ?? await AddSecondDiskAsync(administrator);
        (await administrator.PostAsync($"/api/admin/users/{userId}/home/move", new { locationId = location }, Token)).Dispose();
        for (var attempt = 0; attempt < 150; attempt++)
        {
            var moves = (await administrator.Client.GetFromJsonAsync<JsonElement>("/api/admin/home-moves", Token)).GetProperty("moves");
            if (moves.EnumerateArray().Count(move => string.Equals(move.GetProperty("state").GetString(), "done", StringComparison.Ordinal)) == movesDone)
            {
                return location;
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The move did not finish within 15 seconds.");
    }

    private async Task<Guid> AddSecondDiskAsync(ApiSession administrator)
    {
        using var added = await administrator.PostAsync("/api/admin/storage-locations", new { name = "Second disk", rootPath = disk.FullName }, Token);
        return (await added.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetGuid();
    }
}
