using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests.Authorization;

/// <summary>
/// What the account <c>ana</c> owns before another caller tries every route: files, a share with <c>cleo</c>, a public
/// link, a drop link, an item in the trash, a file version, a calendar event, a contact, a conversation, an API token and an
/// app password. Each piece of content carries a marker that no other caller may ever read, and <see cref="SnapshotAsync"/>
/// reads everything back through ana's own session, so a change made by someone else shows as a difference.
/// </summary>
internal sealed class OwnerEstate : IDisposable
{
    public const string PrivateMarker = "MXPRIVATE7Q";
    public const string VersionMarker = "MXVERSION7Q";
    public const string SharedMarker = "MXSHARED7Q";
    public const string SharedFileMarker = "MXONEFILE7Q";
    public const string LinkedMarker = "MXLINKED7Q";
    public const string TrashMarker = "MXTRASH7Q";
    public const string EventMarker = "MXEVENT7Q";
    public const string ContactMarker = "MXCONTACT7Q";
    public const string ChatMarker = "MXCHAT7Q";

    public const string PrivateFile = "Private/notes.txt";

    /// <summary>Every right a token of an account can carry. A monitoring token carries <c>status:read</c> alone.</summary>
    public static IReadOnlyList<string> UserScopes => [.. Tidhold.Server.Api.ApiScopeNames.All.Where(scope => !string.Equals(scope, "status:read", StringComparison.Ordinal))];

    /// <summary>A folder nobody may unlock but ana.</summary>
    public const string ProtectedFolder = "Kept";

    public const string SharedFolder = "Shared";
    public const string SharedFile = "plan.txt";

    /// <summary>A file shared on its own, in the same folder as <see cref="PrivateFile"/>.</summary>
    public const string SingleFile = "memo.txt";

    private OwnerEstate(TidholdServerFactory factory, ShareTestSession owner, ShareTestSession grantee)
    {
        Factory = factory;
        Owner = owner;
        Grantee = grantee;
    }

    public TidholdServerFactory Factory { get; }

    public ShareTestSession Owner { get; }

    public ShareTestSession Grantee { get; }

    public Guid ShareId { get; private set; }

    public Guid FileShareId { get; private set; }

    public Guid LinkId { get; private set; }

    public string LinkToken { get; private set; } = string.Empty;

    public Guid DropId { get; private set; }

    public string DropToken { get; private set; } = string.Empty;

    public Guid TrashId { get; private set; }

    public Guid VersionId { get; private set; }

    public Guid CalendarId { get; private set; }

    public string CalendarHref { get; private set; } = string.Empty;

    public Guid AddressBookId { get; private set; }

    public string AddressBookHref { get; private set; } = string.Empty;

    public Guid ConversationId { get; private set; }

    public Guid TokenId { get; private set; }

    public Guid AppPasswordId { get; private set; }

    public Guid ProtectedFolderId { get; private set; }

    public Guid GroupId { get; private set; }

    public Guid LocationId { get; private set; }

    /// <summary>Folder of ana's home below its storage location, to aim paths that climb out of another home at it.</summary>
    public string HomeFolder { get; private set; } = string.Empty;

    /// <summary>Every identifier of something ana owns, to put in the place of any identifier a route takes.</summary>
    public IReadOnlyList<Guid> ResourceIds =>
        [ShareId, FileShareId, LinkId, DropId, TrashId, VersionId, CalendarId, AddressBookId, ConversationId, TokenId, AppPasswordId, GroupId, LocationId, ProtectedFolderId, Owner.UserId, Grantee.UserId];

    /// <summary>Markers nobody but ana may read, whatever route they call.</summary>
    public static IReadOnlyList<string> PrivateMarkers => [PrivateMarker, VersionMarker, TrashMarker, EventMarker, ContactMarker, ChatMarker];

    public static async Task<OwnerEstate> CreateAsync(TidholdServerFactory factory, CancellationToken cancellationToken)
    {
        var owner = await ShareTestSession.SignInAsync(factory, "ana");
        var grantee = await ShareTestSession.SignInAsync(factory, "cleo");
        var estate = new OwnerEstate(factory, owner, grantee);
        await estate.FillAsync(cancellationToken);
        return estate;
    }

    /// <summary>Reads back, as ana, everything ana owns, in a form two calls can compare.</summary>
    public async Task<string> SnapshotAsync(CancellationToken cancellationToken)
    {
        var parts = new List<string>
        {
            await TreeAsync(string.Empty, cancellationToken),
            await TextAsync("/api/account", cancellationToken),
            await TextAsync("/api/account/security", cancellationToken),
            await TextAsync("/api/account/api-tokens", cancellationToken),
            await TextAsync("/api/account/app-passwords", cancellationToken),
            await TextAsync("/api/protected-folders", cancellationToken),
            await TextAsync("/api/shares", cancellationToken),
            await TextAsync($"/api/shares/{ShareId}", cancellationToken),
            await TextAsync($"/api/shares/{FileShareId}", cancellationToken),
            await TextAsync("/api/links/overview", cancellationToken),
            await TextAsync("/api/trash", cancellationToken),
            await TextAsync($"/api/files/versions?path={Uri.EscapeDataString(PrivateFile)}", cancellationToken),
            await TextAsync($"/api/chat/conversations/{ConversationId}/messages", cancellationToken),
            JsonSerializer.Serialize((await Owner.GetJsonAsync("/api/collections")).GetProperty("owned")),
            await StoredAsync(cancellationToken),
        };
        return Volatile.Replace(string.Join('\n', parts), string.Empty);
    }

    public void Dispose()
    {
        Owner.Dispose();
        Grantee.Dispose();
    }

    private async Task FillAsync(CancellationToken cancellationToken)
    {
        await Owner.CreateFolderAsync("Private");
        await Owner.CreateFolderAsync(SharedFolder);
        await Owner.CreateFolderAsync("Linked");
        await Owner.CreateFolderAsync("Drop");
        await UploadAsync(PrivateFile, VersionMarker, cancellationToken);
        await UploadAsync(PrivateFile, PrivateMarker, cancellationToken);
        await UploadAsync($"{SharedFolder}/{SharedFile}", SharedMarker, cancellationToken);
        await UploadAsync($"Private/{SingleFile}", SharedFileMarker, cancellationToken);
        await UploadAsync("Linked/photo.txt", LinkedMarker, cancellationToken);
        await UploadAsync("old.txt", TrashMarker, cancellationToken);
        (await Owner.DeleteAsync("old.txt")).Dispose();

        ShareId = await Owner.ShareAsync(SharedFolder);
        (await Owner.GrantAsync(ShareId, "user", Grantee.UserId, "read")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        FileShareId = await Owner.ShareAsync($"Private/{SingleFile}");
        (await Owner.GrantAsync(FileShareId, "user", Grantee.UserId, "read")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (LinkId, LinkToken) = await CreateLinkAsync("Linked", drop: false, cancellationToken);
        (DropId, DropToken) = await CreateLinkAsync("Drop", drop: true, cancellationToken);
        TrashId = (await Owner.GetJsonAsync("/api/trash")).GetProperty("items")[0].GetProperty("id").GetGuid();
        VersionId = (await Owner.GetJsonAsync($"/api/files/versions?path={Uri.EscapeDataString(PrivateFile)}")).GetProperty("versions")[0].GetProperty("id").GetGuid();

        (CalendarId, CalendarHref) = await OwnedCollectionAsync("calendar");
        (AddressBookId, AddressBookHref) = await OwnedCollectionAsync("addressbook");
        await ImportAsync(CalendarId, $"BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Tests//EN\r\nBEGIN:VEVENT\r\nUID:secret\r\nDTSTAMP:20261220T080000Z\r\nDTSTART:20261224T180000Z\r\nDTEND:20261224T200000Z\r\nSUMMARY:{EventMarker}\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n", cancellationToken);
        await ImportAsync(AddressBookId, $"BEGIN:VCARD\r\nVERSION:3.0\r\nUID:secret\r\nFN:{ContactMarker}\r\nN:{ContactMarker};;;;\r\nEND:VCARD\r\n", cancellationToken);

        ConversationId = await CreateConversationAsync(cancellationToken);
        TokenId = (await Owner.Api.CreateTokenAsync([.. OwnerEstate.UserScopes])).Id;
        AppPasswordId = (await DavTestClients.CreateAppPasswordAsync(Owner, "laptop")).Id;
        using (var kept = await Owner.Api.PostAsync("/api/files/folders", new { path = ProtectedFolder }, cancellationToken))
        {
            kept.IsSuccessStatusCode.Should().BeTrue(await kept.Content.ReadAsStringAsync(cancellationToken));
        }

        using (var guarded = await Owner.Api.PostAsync("/api/protected-folders", new { path = ProtectedFolder }, cancellationToken))
        {
            guarded.IsSuccessStatusCode.Should().BeTrue(await guarded.Content.ReadAsStringAsync(cancellationToken));
        }

        ProtectedFolderId = (await Owner.GetJsonAsync("/api/protected-folders")).GetProperty("folders")[0].GetProperty("id").GetGuid();
        GroupId = await Factory.CreateGroupAsync("family", Owner.UserId, Grantee.UserId);

        await using var scope = Factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        var home = await database.UserHomes.SingleAsync(entry => entry.UserId == Owner.UserId, cancellationToken);
        HomeFolder = home.Folder;
        LocationId = home.LocationId;
    }

    /// <summary>
    /// Gives <paramref name="caller"/> files, a version and a trashed file at the same paths as ana's, with content that
    /// carries no marker, or puts them back after a probe moved or deleted them. A route that checks the path in the caller's own home then finds a file there, so the only thing
    /// left between the caller and ana's things is the check of who owns them.
    /// </summary>
    public static async Task MirrorAsync(ShareTestSession caller, CancellationToken cancellationToken)
    {
        foreach (var folder in new[] { "Private", SharedFolder, "Linked", "Drop" })
        {
            using var created = await caller.Api.PostAsync("/api/files/folders", new { path = folder, keepExisting = true }, cancellationToken);
            created.IsSuccessStatusCode.Should().BeTrue(await created.Content.ReadAsStringAsync(cancellationToken));
        }

        await UploadAsync(caller, PrivateFile, "decoy one", cancellationToken);
        await UploadAsync(caller, PrivateFile, "decoy two", cancellationToken);
        await UploadAsync(caller, $"{SharedFolder}/{SharedFile}", "decoy", cancellationToken);
        await UploadAsync(caller, "Linked/photo.txt", "decoy", cancellationToken);
        await UploadAsync(caller, "old.txt", "decoy", cancellationToken);
        (await caller.DeleteAsync("old.txt")).Dispose();
    }

    private Task UploadAsync(string path, string content, CancellationToken cancellationToken) => UploadAsync(Owner, path, content, cancellationToken);

    private static async Task UploadAsync(ShareTestSession session, string path, string content, CancellationToken cancellationToken)
    {
        using var response = await session.Api.SendContentAsync(
            HttpMethod.Put, $"/api/files/content?path={Uri.EscapeDataString(path)}&overwrite=true", new ByteArrayContent(Encoding.UTF8.GetBytes(content)), cancellationToken);
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync(cancellationToken));
    }

    private async Task<(Guid Id, string Token)> CreateLinkAsync(string path, bool drop, CancellationToken cancellationToken)
    {
        using var response = await Owner.Api.PostAsync("/api/links", new { path, expiresAt = DateTimeOffset.UtcNow.AddDays(3), drop }, cancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(cancellationToken));
        var body = await response.ReadJsonAsync(cancellationToken);
        return (body.GetProperty("id").GetGuid(), body.GetProperty("token").GetString() ?? string.Empty);
    }

    private async Task<(Guid Id, string Href)> OwnedCollectionAsync(string kind)
    {
        var collection = (await Owner.GetJsonAsync("/api/collections")).GetProperty("owned").EnumerateArray()
            .First(entry => string.Equals(entry.GetProperty("kind").GetString(), kind, StringComparison.Ordinal));
        return (collection.GetProperty("id").GetGuid(), collection.GetProperty("href").GetString() ?? string.Empty);
    }

    private async Task ImportAsync(Guid collection, string text, CancellationToken cancellationToken)
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(text));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var response = await Owner.Api.SendContentAsync(HttpMethod.Post, $"/api/collections/{collection}/import", content, cancellationToken);
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync(cancellationToken));
    }

    private async Task<Guid> CreateConversationAsync(CancellationToken cancellationToken)
    {
        // The conversation is with a third account, so that neither caller of the tests is a member of it.
        var dan = await Factory.CreateUserAsync("dan");
        using var created = await Owner.Api.PostAsync("/api/chat/conversations", new { userIds = new[] { dan }, groupIds = Array.Empty<Guid>() }, cancellationToken);
        created.IsSuccessStatusCode.Should().BeTrue(await created.Content.ReadAsStringAsync(cancellationToken));
        var id = (await created.ReadJsonAsync(cancellationToken)).GetProperty("id").GetGuid();
        using var sent = await Owner.Api.PostAsync($"/api/chat/conversations/{id}/messages", new { text = ChatMarker }, cancellationToken);
        sent.IsSuccessStatusCode.Should().BeTrue(await sent.Content.ReadAsStringAsync(cancellationToken));
        return id;
    }

    private async Task<string> TreeAsync(string folder, CancellationToken cancellationToken)
    {
        var listing = await Owner.GetJsonAsync($"/api/files/list?path={Uri.EscapeDataString(folder)}");
        var lines = new List<string>();
        foreach (var entry in listing.GetProperty("entries").EnumerateArray())
        {
            var name = entry.GetProperty("name").GetString() ?? string.Empty;
            var path = folder.Length == 0 ? name : $"{folder}/{name}";
            lines.Add(entry.GetProperty("isFolder").GetBoolean()
                ? $"{path}/\n{await TreeAsync(path, cancellationToken)}"
                : $"{path} {await TextAsync($"/api/files/content?path={Uri.EscapeDataString(path)}", cancellationToken)}");
        }

        return string.Join('\n', lines);
    }

    private async Task<string> TextAsync(string path, CancellationToken cancellationToken)
    {
        using var response = await Owner.Api.Client.GetAsync(new Uri(path, UriKind.Relative), cancellationToken);
        return $"{path} {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancellationToken)}";
    }

    /// <summary>The addresses of ana's stored event and card, as calendar and contact clients see them.</summary>
    public async Task<IReadOnlyList<string>> ObjectHrefsAsync(CancellationToken cancellationToken)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        var events = await database.PimObjects.AsNoTracking().Where(entry => entry.CollectionId == CalendarId).Select(entry => entry.Name).ToListAsync(cancellationToken);
        var cards = await database.PimObjects.AsNoTracking().Where(entry => entry.CollectionId == AddressBookId).Select(entry => entry.Name).ToListAsync(cancellationToken);
        return [.. events.Select(name => CalendarHref.TrimEnd('/') + "/" + name), .. cards.Select(name => AddressBookHref.TrimEnd('/') + "/" + name)];
    }

    // What ana's own reads cannot show: the stored calendar objects and the account row with its password and second factor.
    private async Task<string> StoredAsync(CancellationToken cancellationToken)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        var objects = await database.PimObjects.AsNoTracking()
            .Where(entry => entry.CollectionId == CalendarId || entry.CollectionId == AddressBookId)
            .OrderBy(entry => entry.Name)
            .Select(entry => entry.Name + " " + entry.Uid + " " + entry.Data)
            .ToListAsync(cancellationToken);
        var account = await database.Users.AsNoTracking().SingleAsync(user => user.Id == Owner.UserId, cancellationToken);
        var roles = await database.UserRoles.AsNoTracking().Where(role => role.UserId == Owner.UserId).Select(role => role.RoleId).ToListAsync(cancellationToken);
        return string.Join('\n', objects) + $"\n{account.UserName} {account.Email} {account.PasswordHash} {account.SecurityStamp} {account.TwoFactorEnabled} {account.LockoutEnd} {string.Join(',', roles)}";
    }

    // Counters and times that move when ana reads or a visitor opens a public link, which is allowed, not when an owner's data changes.
    private static readonly System.Text.RegularExpressions.Regex Volatile = new(
        "\"(downloads|downloadCount|lastUsedAt|lastUsed|lastSeenAt|lastActivityAt|unread|unreadCount)\":[^,}\\]]*", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));
}
