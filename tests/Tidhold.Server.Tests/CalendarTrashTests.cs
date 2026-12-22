using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using static Tidhold.Server.Tests.PimTestClients;

namespace Tidhold.Server.Tests;

/// <summary>Deleted calendars and address books go to the trash of their owner, with their objects (ADR 0048).</summary>
public sealed class CalendarTrashTests
{
    private const string Collections = "/api/collections";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Delete_WhenACalendarIsDeleted_ListsItInTheTrashWithItsKindAndItsEvents()
    {
        using var test = await PimTestAccount.StartAsync();
        var id = await CreateAsync(test.Session, "calendar", "Work");
        await PutAsync(test.Client, $"/dav-calendars/{id:N}/a.ics", Event("a"));
        await PutAsync(test.Client, $"/dav-calendars/{id:N}/b.ics", Event("b"));

        using var delete = await test.Session.Api.DeleteAsync($"{Collections}/{id}", Token);
        var trash = await test.Session.GetJsonAsync("/api/trash");

        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var item = trash.GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;
        item.GetProperty("id").GetGuid().Should().Be(id);
        item.GetProperty("kind").GetString().Should().Be("calendar");
        item.GetProperty("name").GetString().Should().Be("Work");
        item.GetProperty("count").GetInt32().Should().Be(2);
        item.GetProperty("size").GetInt64().Should().BeGreaterThan(0);
        item.GetProperty("deletedBy").GetString().Should().Be("ana");
        (item.GetProperty("expiresAt").GetDateTimeOffset() - item.GetProperty("deletedAt").GetDateTimeOffset()).Should().Be(TimeSpan.FromDays(30));
    }

    [Fact]
    public async Task Delete_WhenAFileIsDeleted_ListsItWithTheKindFile()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("notes.txt", [1]);
        (await ana.DeleteAsync("notes.txt")).Dispose();

        var item = (await ana.GetJsonAsync("/api/trash")).GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;

        item.GetProperty("kind").GetString().Should().Be("file");
        item.GetProperty("count").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Delete_WhenACalendarIsInTheTrash_HidesItFromClientsAndFromTheCollectionList()
    {
        using var test = await PimTestAccount.StartAsync();
        var id = await CreateAsync(test.Session, "calendar", "Work");
        var href = $"/dav-calendars/{id:N}/";
        await PutAsync(test.Client, $"{href}a.ics", Event("a"));

        (await test.Session.Api.DeleteAsync($"{Collections}/{id}", Token)).Dispose();
        using var home = await test.Client.SendAsync(Propfind("/dav-calendars/", "1"), Token);
        var hrefs = Hrefs(await MultistatusAsync(home));
        using var collection = await test.Client.SendAsync(Propfind(href, "0"), Token);
        using var item = await test.Client.GetAsync(new Uri($"{href}a.ics", UriKind.Relative), Token);
        using var put = await test.Client.SendAsync(Put($"{href}b.ics", Event("b"), create: true), Token);
        using var sync = await test.Client.SendAsync(Report(href, Sync(string.Empty), "0"), Token);
        var owned = (await test.Session.GetJsonAsync(Collections)).GetProperty("owned").EnumerateArray().Select(entry => entry.GetProperty("id").GetGuid());

        hrefs.Should().NotContain(href);
        collection.StatusCode.Should().Be(HttpStatusCode.NotFound);
        item.StatusCode.Should().Be(HttpStatusCode.NotFound);
        put.StatusCode.Should().Be(HttpStatusCode.NotFound);
        sync.StatusCode.Should().Be(HttpStatusCode.NotFound);
        owned.Should().NotContain(id);
    }

    [Fact]
    public async Task Restore_WhenACalendarWasDeleted_BringsItBackWithItsEventsAndANewSyncToken()
    {
        using var test = await PimTestAccount.StartAsync();
        var id = await CreateAsync(test.Session, "calendar", "Work");
        var href = $"/dav-calendars/{id:N}/";
        await PutAsync(test.Client, $"{href}a.ics", Event("a"));
        using var initial = await test.Client.SendAsync(Report(href, Sync(string.Empty), "0"), Token);
        var token = (await MultistatusAsync(initial)).Root?.Element(WebDav + "sync-token")?.Value ?? string.Empty;
        (await test.Session.Api.DeleteAsync($"{Collections}/{id}", Token)).Dispose();

        using var restore = await RestoreAsync(test.Session, id);
        using var home = await test.Client.SendAsync(Propfind("/dav-calendars/", "1"), Token);
        var hrefs = Hrefs(await MultistatusAsync(home));
        using var item = await test.Client.GetAsync(new Uri($"{href}a.ics", UriKind.Relative), Token);
        using var stale = await test.Client.SendAsync(Report(href, Sync(token), "0"), Token);
        using var full = await test.Client.SendAsync(Report(href, Sync(string.Empty), "0"), Token);
        var fresh = await MultistatusAsync(full);

        restore.StatusCode.Should().Be(HttpStatusCode.OK);
        var restored = await restore.ReadJsonAsync(Token);
        restored.GetProperty("kind").GetString().Should().Be("calendar");
        restored.GetProperty("name").GetString().Should().Be("Work");
        hrefs.Should().Contain(href);
        item.StatusCode.Should().Be(HttpStatusCode.OK);
        stale.StatusCode.Should().Be(HttpStatusCode.Forbidden, "a client that synced before the deletion must read the whole collection again");
        XDocument.Parse(await stale.Content.ReadAsStringAsync(Token)).Descendants(WebDav + "valid-sync-token").Should().ContainSingle();
        Hrefs(fresh).Should().Equal($"{href}a.ics");
        (fresh.Root?.Element(WebDav + "sync-token")?.Value ?? string.Empty).Should().NotBe(token);
        (await test.Session.GetJsonAsync("/api/trash")).GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Restore_WhenTheNameIsTakenAgain_AddsANumberToTheName()
    {
        using var test = await PimTestAccount.StartAsync();
        var id = await CreateAsync(test.Session, "addressbook", "Family");
        (await test.Session.Api.DeleteAsync($"{Collections}/{id}", Token)).Dispose();
        await CreateAsync(test.Session, "addressbook", "Family");

        using var restore = await RestoreAsync(test.Session, id);
        var names = (await test.Session.GetJsonAsync(Collections)).GetProperty("owned").EnumerateArray()
            .Where(entry => string.Equals(entry.GetProperty("kind").GetString(), "addressbook", StringComparison.Ordinal))
            .Select(entry => entry.GetProperty("name").GetString());

        restore.StatusCode.Should().Be(HttpStatusCode.OK);
        (await restore.ReadJsonAsync(Token)).GetProperty("name").GetString().Should().Be("Family (2)");
        names.Should().Contain(["Family", "Family (2)"]);
    }

    [Fact]
    public async Task Restore_WhenTheAccountHoldsTheMostCollections_Answers409AndKeepsItInTheTrash()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumCollectionsPerAccount", "2"));
        var calendar = (await test.Session.GetJsonAsync(Collections)).GetProperty("owned").EnumerateArray()
            .Single(entry => string.Equals(entry.GetProperty("kind").GetString(), "calendar", StringComparison.Ordinal)).GetProperty("id").GetGuid();
        (await test.Session.Api.DeleteAsync($"{Collections}/{calendar}", Token)).Dispose();
        _ = await test.Session.GetJsonAsync(Collections);

        using var restore = await RestoreAsync(test.Session, calendar);

        restore.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await test.Session.GetJsonAsync("/api/trash")).GetProperty("items").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Delete_WhenTheCalendarIsShared_StopsTheShareUntilItIsRestored()
    {
        using var test = await PimTestAccount.StartAsync();
        var (bob, bobClient) = await test.AddAccountAsync("bob");
        using var _ = bob;
        using var __ = bobClient;
        var id = await CreateAsync(test.Session, "calendar", "Family");
        var href = $"/dav-calendars/{id:N}/";
        (await test.Session.Api.PutAsync($"{Collections}/{id}/grants", new { kind = "user", id = bob.UserId, right = "read" }, Token)).Dispose();

        (await test.Session.Api.DeleteAsync($"{Collections}/{id}", Token)).Dispose();
        using var whileDeleted = await bobClient.SendAsync(Propfind(href, "0"), Token);
        var sharedWhileDeleted = (await bob.GetJsonAsync(Collections)).GetProperty("shared").GetArrayLength();
        (await RestoreAsync(test.Session, id)).Dispose();
        using var afterRestore = await bobClient.SendAsync(Propfind(href, "0"), Token);

        whileDeleted.StatusCode.Should().Be(HttpStatusCode.NotFound);
        sharedWhileDeleted.Should().Be(0);
        afterRestore.StatusCode.Should().Be((HttpStatusCode)207);
    }

    [Fact]
    public async Task Manage_WhenTheCalendarIsInTheTrash_IsNotFound()
    {
        using var test = await PimTestAccount.StartAsync();
        var bob = await test.Factory.CreateUserAsync("bob");
        var id = await CreateAsync(test.Session, "calendar", "Work");
        (await test.Session.Api.DeleteAsync($"{Collections}/{id}", Token)).Dispose();

        using var rename = await test.Session.Api.PutAsync($"{Collections}/{id}", new { name = "Office" }, Token);
        using var grant = await test.Session.Api.PutAsync($"{Collections}/{id}/grants", new { kind = "user", id = bob, right = "read" }, Token);
        using var deleteAgain = await test.Session.Api.DeleteAsync($"{Collections}/{id}", Token);

        rename.StatusCode.Should().Be(HttpStatusCode.NotFound);
        grant.StatusCode.Should().Be(HttpStatusCode.NotFound);
        deleteAgain.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Restore_WhenTheCalendarBelongsToAnotherUser_Answers404()
    {
        using var test = await PimTestAccount.StartAsync();
        using var eve = await ShareTestSession.SignInAsync(test.Factory, "eve");
        var id = await CreateAsync(test.Session, "calendar", "Work");
        (await test.Session.Api.DeleteAsync($"{Collections}/{id}", Token)).Dispose();

        using var restore = await RestoreAsync(eve, id);
        using var forget = await eve.Api.DeleteAsync($"/api/trash/{id}", Token);

        restore.StatusCode.Should().Be(HttpStatusCode.NotFound);
        forget.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await test.Session.GetJsonAsync("/api/trash")).GetProperty("items").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task StorageUsage_WhenACalendarIsInTheTrash_StillCountsItsEventsUntilItIsDeletedForGood()
    {
        using var test = await PimTestAccount.StartAsync();
        var id = await CreateAsync(test.Session, "calendar", "Work");
        var text = Event("counted", extra: $"DESCRIPTION:{new string('x', 5000)}");
        await PutAsync(test.Client, $"/dav-calendars/{id:N}/counted.ics", text);
        (await test.Session.Api.DeleteAsync($"{Collections}/{id}", Token)).Dispose();
        var usages = test.Factory.Services.GetRequiredService<StorageUsageCache>();

        usages.Forget(test.Session.UserId);
        var inTheTrash = (await test.Session.GetJsonAsync("/api/account/storage")).GetProperty("usedBytes").GetInt64();
        using var deleteForever = await test.Session.Api.DeleteAsync($"/api/trash/{id}", Token);
        var afterwards = (await test.Session.GetJsonAsync("/api/account/storage")).GetProperty("usedBytes").GetInt64();

        inTheTrash.Should().BeGreaterThanOrEqualTo(text.Length, "a deleted calendar takes room until it leaves the trash, as deleted files do");
        deleteForever.StatusCode.Should().Be(HttpStatusCode.NoContent);
        afterwards.Should().BeLessThan(text.Length);
    }

    [Fact]
    public async Task DeleteForever_WhenACalendarIsInTheTrash_RemovesItAndItsEvents()
    {
        using var test = await PimTestAccount.StartAsync();
        var id = await CreateAsync(test.Session, "calendar", "Work");
        await PutAsync(test.Client, $"/dav-calendars/{id:N}/a.ics", Event("a"));
        (await test.Session.Api.DeleteAsync($"{Collections}/{id}", Token)).Dispose();

        using var delete = await test.Session.Api.DeleteAsync($"/api/trash/{id}", Token);
        using var restore = await RestoreAsync(test.Session, id);

        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        restore.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await using var scope = test.Factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        (await database.PimCollections.AnyAsync(collection => collection.Id == id, Token)).Should().BeFalse();
        (await database.PimObjects.AnyAsync(item => item.CollectionId == id, Token)).Should().BeFalse();
    }

    [Fact]
    public async Task Empty_WhenTheTrashHoldsAnAddressBookAndAFile_RemovesBoth()
    {
        using var test = await PimTestAccount.StartAsync();
        var id = await CreateAsync(test.Session, "addressbook", "Old contacts");
        (await test.Session.Api.DeleteAsync($"{Collections}/{id}", Token)).Dispose();
        await test.Session.UploadFileAsync("old.txt", [1]);
        (await test.Session.DeleteAsync("old.txt")).Dispose();

        using var empty = await test.Session.Api.DeleteAsync("/api/trash", Token);

        empty.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await test.Session.GetJsonAsync("/api/trash")).GetProperty("items").GetArrayLength().Should().Be(0);
        await using var scope = test.Factory.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().PimCollections.AnyAsync(collection => collection.Id == id, Token)).Should().BeFalse();
    }

    [Fact]
    public async Task Purge_WhenTheRetentionHasPassed_DeletesTheAddressBookAndKeepsTheRecentOne()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));
        using var factory = new TidholdServerFactory(configureServices: services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var old = await CreateAsync(ana, "addressbook", "Old");
        var recent = await CreateAsync(ana, "addressbook", "Recent");
        (await ana.Api.DeleteAsync($"{Collections}/{old}", Token)).Dispose();
        clock.Advance(TimeSpan.FromDays(20));
        (await ana.Api.DeleteAsync($"{Collections}/{recent}", Token)).Dispose();
        clock.Advance(TimeSpan.FromDays(11));

        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TrashPurger>().PurgeExpiredAsync(Token);

        var left = await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().PimCollections
            .Where(collection => collection.Id == old || collection.Id == recent)
            .Select(collection => collection.Id)
            .ToListAsync(Token);
        left.Should().Equal(recent);
    }

    private static async Task<Guid> CreateAsync(ShareTestSession session, string kind, string name)
    {
        using var response = await session.Api.PostAsync(Collections, new { kind, name }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.ReadJsonAsync(Token)).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> RestoreAsync(ShareTestSession session, Guid id) => session.Api.PostAsync($"/api/trash/{id}/restore", null, Token);

    private static async Task PutAsync(HttpClient client, string path, string text)
    {
        using var response = await client.SendAsync(Put(path, text, create: true), Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    private static string Sync(string token) =>
        $"""
        <?xml version="1.0" encoding="utf-8" ?>
        <d:sync-collection xmlns:d="DAV:"><d:sync-token>{token}</d:sync-token><d:sync-level>1</d:sync-level><d:prop><d:getetag/></d:prop></d:sync-collection>
        """;
}
