using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Administration;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

public sealed class AccountDeletionTests : IDisposable
{
    private readonly DirectoryInfo _disk = Directory.CreateTempSubdirectory("tidhold-deletion-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (_disk.Exists)
        {
            _disk.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Delete_WhenApplied_SetsTheHomeAsideAndFreesTheUserName()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await bob.UploadAsync("notes.txt")).Dispose();

        using var response = await administrator.DeleteAsync($"/api/admin/users/{bob.UserId}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var stranger = await ApiSession.StartAsync(factory, Token);
        using var signIn = await stranger.SignInAsync("bob", AccountSeeder.Password, Token);
        signIn.IsSuccessStatusCode.Should().BeFalse();
        Directory.EnumerateFiles(DeletedFolder(factory), "notes.txt", SearchOption.AllDirectories)
            .Should().ContainSingle().Which.Should().Contain($"{Path.DirectorySeparatorChar}home{Path.DirectorySeparatorChar}");
        var deleted = await DeletedAccountsAsync(administrator);
        deleted.EnumerateArray().Select(entry => entry.GetProperty("userName").GetString()).Should().Equal("bob");
        deleted[0].GetProperty("sizeBytes").GetInt64().Should().Be(3);
        await factory.CreateUserAsync("bob");
    }

    [Fact]
    public async Task Delete_WhenTheUserHasATrash_SetsTheTrashAsideToo()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await bob.UploadAsync("old.txt")).Dispose();
        (await bob.DeleteAsync("old.txt")).Dispose();

        (await administrator.DeleteAsync($"/api/admin/users/{bob.UserId}", Token)).Dispose();

        Directory.Exists(Path.Combine(factory.DataDirectory, "files", TrashStore.Folder, bob.UserId.ToString("N"))).Should().BeFalse();
        Directory.EnumerateFiles(DeletedFolder(factory), "old.txt", SearchOption.AllDirectories)
            .Should().ContainSingle().Which.Should().Contain($"{Path.DirectorySeparatorChar}trash{Path.DirectorySeparatorChar}");
    }

    [Fact]
    public async Task Delete_WhenTheAccountSharedAFolder_RemovesTheShare()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Photos");
        var share = await ana.ShareAsync("Photos");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();

        (await administrator.DeleteAsync($"/api/admin/users/{ana.UserId}", Token)).Dispose();

        (await bob.GetJsonAsync("/api/shares/incoming")).GetRawText().Should().NotContain(share.ToString());
    }

    // A stolen session of an administrator must not be enough to remove someone and their files.
    [Theory]
    [InlineData("users")]
    [InlineData("deleted-accounts")]
    public async Task Delete_WhenThePasswordWasNotTypedAgain_Answers403AndDeletesNothing(string list)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");

        using var response = await administrator.DeleteAsync($"/api/admin/{list}/{bob.UserId}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.ReadJsonAsync(Token)).GetProperty("type").GetString().Should().Be("reauthentication-required");
        (await DeletedAccountsAsync(administrator)).EnumerateArray().Should().BeEmpty();
        (await bob.NamesAsync(string.Empty)).Should().BeEmpty("the account still works");
    }

    [Fact]
    public async Task Delete_OnTheAdministratorsOwnAccount_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);
        var self = (await administrator.Client.GetFromJsonAsync<JsonElement>("/api/admin/users", Token)).EnumerateArray()
            .Single(user => string.Equals(user.GetProperty("userName").GetString(), AdministratorSession.UserName, StringComparison.Ordinal))
            .GetProperty("id").GetGuid();

        using var response = await administrator.DeleteAsync($"/api/admin/users/{self}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Delete_WhenTheAccountIsUnknown_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);

        using var response = await administrator.DeleteAsync($"/api/admin/users/{Guid.NewGuid()}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RemoveDeletedAccount_WhenAsked_DeletesTheFilesAndTheEntry()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await bob.UploadAsync("notes.txt")).Dispose();
        (await bob.DeleteAsync("notes.txt")).Dispose();
        (await bob.UploadAsync("kept.txt")).Dispose();
        (await administrator.DeleteAsync($"/api/admin/users/{bob.UserId}", Token)).Dispose();
        var record = (await DeletedAccountsAsync(administrator))[0].GetProperty("id").GetGuid();

        using var response = await administrator.DeleteAsync($"/api/admin/deleted-accounts/{record}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        Directory.EnumerateFileSystemEntries(DeletedFolder(factory)).Should().BeEmpty();
        (await DeletedAccountsAsync(administrator)).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Delete_WhenTheTrashIsOnAnUnreachableLocation_Answers409AndKeepsTheAccount()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await bob.UploadAsync("notes.txt")).Dispose();
        await InsertTrashItemAsync(factory, bob.UserId, await AddLocationAsync(administrator));
        _disk.Delete(recursive: true);

        using var response = await administrator.DeleteAsync($"/api/admin/users/{bob.UserId}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await DeletedAccountsAsync(administrator)).GetArrayLength().Should().Be(0);
        using var stranger = await ApiSession.StartAsync(factory, Token);
        using var signIn = await stranger.SignInAsync("bob", AccountSeeder.Password, Token);
        signIn.IsSuccessStatusCode.Should().BeTrue();
    }

    [Fact]
    public async Task RemoveDeletedAccount_WhenALocationIsUnreachable_Answers409AndKeepsTheEntry()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await AddLocationAsync(administrator);
        (await administrator.DeleteAsync($"/api/admin/users/{bob.UserId}", Token)).Dispose();
        var record = (await DeletedAccountsAsync(administrator))[0].GetProperty("id").GetGuid();
        _disk.Delete(recursive: true);

        using var response = await administrator.DeleteAsync($"/api/admin/deleted-accounts/{record}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await DeletedAccountsAsync(administrator)).GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task RemoveLocation_WhenItHoldsFilesOfADeletedAccount_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var location = await AddLocationAsync(administrator);
        (await administrator.DeleteAsync($"/api/admin/users/{bob.UserId}", Token)).Dispose();
        var record = (await DeletedAccountsAsync(administrator))[0].GetProperty("id").GetGuid();
        Directory.CreateDirectory(Path.Combine(_disk.FullName, "deleted", record.ToString("N"), "trash"));

        using var response = await administrator.DeleteAsync($"/api/admin/storage-locations/{location}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task RemoveDeletedAccount_WhenAStopLeftTheFilesInPlace_RemovesThemThere()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await bob.UploadAsync("notes.txt")).Dispose();
        var record = await InsertDeletedAccountAsync(factory, bob.UserId);
        var home = Path.Combine(factory.DataDirectory, "files", "homes", bob.UserId.ToString("N"));

        using var response = await administrator.DeleteAsync($"/api/admin/deleted-accounts/{record}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        Directory.Exists(home).Should().BeFalse();
    }

    private async Task<Guid> AddLocationAsync(ApiSession administrator)
    {
        using var response = await administrator.PostAsync("/api/admin/storage-locations", new { name = "Second disk", rootPath = _disk.FullName }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetGuid();
    }

    private static async Task InsertTrashItemAsync(TidholdServerFactory factory, Guid ownerId, Guid locationId)
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        database.TrashItems.Add(new TrashItem
        {
            Id = Guid.NewGuid(),
            OwnerId = ownerId,
            LocationId = locationId,
            Path = "old.txt",
            Name = "old.txt",
            Size = 3,
            DeletedBy = "bob",
            DeletedAt = DateTimeOffset.UtcNow,
        });
        await database.SaveChangesAsync(Token);
    }

    // What a stop between the deletion of the rows and the renames leaves: the entry, with the files still in their place.
    private static async Task<Guid> InsertDeletedAccountAsync(TidholdServerFactory factory, Guid userId)
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        var home = await database.UserHomes.SingleAsync(entry => entry.UserId == userId, Token);
        var account = new DeletedAccount
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            UserName = "bob",
            DisplayName = "bob",
            LocationId = home.LocationId,
            DeletedBy = AdministratorSession.UserName,
            DeletedAt = DateTimeOffset.UtcNow,
        };
        database.DeletedAccounts.Add(account);
        await database.SaveChangesAsync(Token);
        return account.Id;
    }

    private static string DeletedFolder(TidholdServerFactory factory) => Path.Combine(factory.DataDirectory, "files", "deleted");

    private static async Task<JsonElement> DeletedAccountsAsync(ApiSession administrator) =>
        (await administrator.Client.GetFromJsonAsync<JsonElement>("/api/admin/deleted-accounts", Token)).GetProperty("accounts");

    [Fact]
    public async Task Delete_WhenTheRequestIsGivenUpWhileAWriteRuns_LeavesTheAccountWritable()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var leases = factory.Services.GetRequiredService<HomeWriteLeases>();
        using var scope = factory.Services.CreateScope();
        using var givenUp = new CancellationTokenSource();
        var running = leases.TryEnter(ana.UserId);

        var deletion = scope.ServiceProvider.GetRequiredService<AccountDeletionService>()
            .DeleteAsync(new DefaultHttpContext { RequestAborted = givenUp.Token }, ana.UserId);
        await givenUp.CancelAsync();
        var waiting = async () => await deletion;
        await waiting.Should().ThrowAsync<OperationCanceledException>();
        running?.Dispose();

        using var next = leases.TryEnter(ana.UserId);
        next.Should().NotBeNull();
    }
}
