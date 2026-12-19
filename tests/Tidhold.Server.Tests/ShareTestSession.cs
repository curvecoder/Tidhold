using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

/// <summary>A signed-in user and the calls the share tests make.</summary>
internal sealed class ShareTestSession(ApiSession session, Guid userId) : IDisposable
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public ApiSession Api { get; } = session;

    public Guid UserId { get; } = userId;

    public static async Task<ShareTestSession> SignInAsync(TidholdServerFactory factory, string userName)
    {
        var userId = await factory.CreateUserAsync(userName);
        var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(userName, AccountSeeder.Password, Token)).Dispose();
        return new ShareTestSession(session, userId);
    }

    public async Task CreateFolderAsync(string path, Guid? share = null)
    {
        using var response = await Api.PostAsync($"/api/files/folders{ShareQuery(share, '?')}", new { path }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    public Task<HttpResponseMessage> UploadAsync(string path, Guid? share = null) =>
        Api.SendContentAsync(HttpMethod.Put, $"/api/files/content?path={Uri.EscapeDataString(path)}{ShareQuery(share, '&')}", new ByteArrayContent([1, 2, 3]), Token);

    public Task<HttpResponseMessage> ListAsync(string path, Guid? share = null) =>
        Api.Client.GetAsync(new Uri($"/api/files/list?path={Uri.EscapeDataString(path)}{ShareQuery(share, '&')}", UriKind.Relative), Token);

    public Task<HttpResponseMessage> DownloadAsync(string path, Guid? share = null) =>
        Api.Client.GetAsync(new Uri($"/api/files/content?path={Uri.EscapeDataString(path)}{ShareQuery(share, '&')}", UriKind.Relative), Token);

    public Task<HttpResponseMessage> MoveAsync(string from, string to, Guid? share = null) =>
        Api.PostAsync($"/api/files/move{ShareQuery(share, '?')}", new { from, to }, Token);

    public Task<HttpResponseMessage> DeleteAsync(string path, Guid? share = null) =>
        Api.DeleteAsync($"/api/files?path={Uri.EscapeDataString(path)}{ShareQuery(share, '&')}", Token);

    public async Task<string?[]> NamesAsync(string path, Guid? share = null)
    {
        using var response = await ListAsync(path, share);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var listing = await response.ReadJsonAsync(Token);
        return [.. listing.GetProperty("entries").EnumerateArray().Select(entry => entry.GetProperty("name").GetString())];
    }

    public async Task<Guid> ShareAsync(string path)
    {
        using var response = await Api.PostAsync("/api/shares", new { path }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.ReadJsonAsync(Token)).GetProperty("id").GetGuid();
    }

    public Task<HttpResponseMessage> GrantAsync(Guid share, string kind, Guid grantee, string right) =>
        Api.SendContentAsync(HttpMethod.Put, $"/api/shares/{share}/grants", JsonContent(new { kind, id = grantee, right }), Token);

    public async Task<JsonElement> GetJsonAsync(string path)
    {
        using var response = await Api.Client.GetAsync(new Uri(path, UriKind.Relative), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.ReadJsonAsync(Token);
    }

    public void Dispose() => Api.Dispose();

    private static string ShareQuery(Guid? share, char separator) => share is { } id ? $"{separator}share={id}" : string.Empty;

    private static StringContent JsonContent(object body) =>
        new(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
}

/// <summary>Database changes the share tests need that no route offers to the users involved.</summary>
internal static class ShareTestData
{
    public static async Task<Guid> CreateGroupAsync(this TidholdServerFactory factory, string name, params Guid[] members)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        var group = new UserGroup { Id = Guid.NewGuid(), Name = name, NormalizedName = name.ToUpperInvariant() };
        group.Members.AddRange(members.Select(member => new UserGroupMember { GroupId = group.Id, UserId = member }));
        database.Groups.Add(group);
        await database.SaveChangesAsync(TestContext.Current.CancellationToken);
        return group.Id;
    }

    public static async Task DisableAsync(this TidholdServerFactory factory, Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<TidholdUser>>();
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new InvalidOperationException($"No user {userId}.");
        user.IsDisabled = true;
        (await users.UpdateAsync(user)).Succeeded.Should().BeTrue();
    }
}
