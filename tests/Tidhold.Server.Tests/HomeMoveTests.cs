using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Tests;

/// <summary>Moving a user's home to another storage location from the administration (ADR 0013).</summary>
public sealed class HomeMoveTests : IDisposable
{
    private const string Moves = "/api/admin/home-moves";

    private readonly DirectoryInfo disk = Directory.CreateTempSubdirectory("tidhold-disk-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Move_WhenTheTargetIsAnotherLocation_MovesTheFilesAndSetsTheOldCopyAside()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        await user.CreateFolderAsync("Photos");
        (await user.UploadAsync("Photos/a.jpg")).Dispose();
        var target = await AddLocationAsync(administrator);

        using var response = await administrator.PostAsync($"/api/admin/users/{user.UserId}/home/move", new { locationId = target }, Token);
        var move = await WaitUntilFinishedAsync(administrator);

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        move.GetProperty("state").GetString().Should().Be("done");
        move.GetProperty("bytesCopied").GetInt64().Should().Be(3);
        File.Exists(Path.Combine(disk.FullName, "homes", user.UserId.ToString("N"), "Photos", "a.jpg")).Should().BeTrue();
        Directory.GetDirectories(Path.Combine(factory.DataDirectory, "files", ".moved")).Should().ContainSingle();
        using var download = await user.DownloadAsync("Photos/a.jpg");
        (await download.Content.ReadAsByteArrayAsync(Token)).Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task Upload_WhileTheHomeIsBeingMoved_Answers423AndReadingStillWorks()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        await InsertRunningMoveAsync(factory, user.UserId, await AddLocationAsync(administrator));

        using var upload = await user.UploadAsync("b.txt");
        using var download = await user.DownloadAsync("a.txt");

        upload.StatusCode.Should().Be(HttpStatusCode.Locked);
        download.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Cancel_WhenTheMoveHasNotSwitched_MakesTheHomeWritableAgain()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        var move = await InsertRunningMoveAsync(factory, user.UserId, await AddLocationAsync(administrator));

        using var cancel = await administrator.PostAsync($"{Moves}/{move}/cancel", null, Token);
        using var upload = await user.UploadAsync("b.txt");

        cancel.StatusCode.Should().Be(HttpStatusCode.NoContent);
        upload.StatusCode.Should().Be(HttpStatusCode.Created);
        (await ListAsync(administrator)).Single().GetProperty("state").GetString().Should().Be("cancelled");
    }

    [Fact]
    public async Task Move_WhenTheTargetHasTooLittleSpace_FailsAndLeavesTheHomeWhereItWas()
    {
        var space = new SettableFreeSpaceReader();
        using var factory = Factory(services => services.AddSingleton<IFreeSpaceReader>(space));
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        var target = await AddLocationAsync(administrator);
        space.AvailableBytes = 1024;

        (await administrator.PostAsync($"/api/admin/users/{user.UserId}/home/move", new { locationId = target }, Token)).Dispose();
        var move = await WaitUntilFinishedAsync(administrator);

        move.GetProperty("state").GetString().Should().Be("failed");
        move.GetProperty("error").GetString().Should().Contain("space");
        Directory.Exists(Path.Combine(disk.FullName, "homes")).Should().BeFalse();
        space.AvailableBytes = long.MaxValue / 2;
        using var upload = await user.UploadAsync("b.txt");
        upload.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Move_WhenTheUserIsAlreadyInTheTarget_Answers409()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        var current = (await administrator.Client.GetFromJsonAsync<JsonElement>("/api/admin/storage-locations", Token)).EnumerateArray().Single().GetProperty("id").GetGuid();

        using var response = await administrator.PostAsync($"/api/admin/users/{user.UserId}/home/move", new { locationId = current }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Move_WhenAMoveOfTheUserIsRunning_Answers409()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        var target = await AddLocationAsync(administrator);
        await InsertRunningMoveAsync(factory, user.UserId, target);

        using var response = await administrator.PostAsync($"/api/admin/users/{user.UserId}/home/move", new { locationId = target }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Move_WhenTheLocationDoesNotExist_Answers404()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var userId = await factory.CreateUserAsync("alice");

        using var response = await administrator.PostAsync($"/api/admin/users/{userId}/home/move", new { locationId = Guid.NewGuid() }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Move_WhenTheUserHasNoFilesYet_PlacesTheHomeInTheTargetAtOnce()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var userId = await factory.CreateUserAsync("alice");
        var target = await AddLocationAsync(administrator);

        using var response = await administrator.PostAsync($"/api/admin/users/{userId}/home/move", new { locationId = target }, Token);
        using var user = await SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        File.Exists(Path.Combine(disk.FullName, "homes", userId.ToString("N"), "a.txt")).Should().BeTrue();
    }

    [Fact]
    public async Task RemoveOldCopy_WhenTheMoveIsDone_DeletesTheFolderSetAside()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        (await administrator.PostAsync($"/api/admin/users/{user.UserId}/home/move", new { locationId = await AddLocationAsync(administrator) }, Token)).Dispose();
        var move = await WaitUntilFinishedAsync(administrator);

        using var response = await administrator.DeleteAsync($"{Moves}/{move.GetProperty("id").GetGuid()}/old-copy", Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        Directory.GetDirectories(Path.Combine(factory.DataDirectory, "files", ".moved")).Should().BeEmpty();
        (await ListAsync(administrator)).Single().GetProperty("oldCopyKept").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Recover_WhenACopyWasCutShortByAStop_StartsTheMoveAgainAndFinishesIt()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        var move = await InsertRunningMoveAsync(factory, user.UserId, await AddLocationAsync(administrator));
        var leftover = Directory.CreateDirectory(Path.Combine(disk.FullName, ".moves", move.ToString("N"))).FullName;
        await File.WriteAllTextAsync(Path.Combine(leftover, "half.txt"), "cut short", Token);

        await RecoverAsync(factory);
        var finished = await WaitUntilFinishedAsync(administrator);

        finished.GetProperty("state").GetString().Should().Be("done");
        Directory.Exists(leftover).Should().BeFalse();
        Directory.GetFiles(Path.Combine(disk.FullName, "homes", user.UserId.ToString("N"))).Select(Path.GetFileName).Should().Equal("a.txt");
    }

    [Fact]
    public async Task Recover_WhenTheHomeHadSwitched_SetsTheOldFolderAside()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        var target = await AddLocationAsync(administrator);
        var move = await InsertRunningMoveAsync(factory, user.UserId, target);
        var old = Path.Combine(factory.DataDirectory, "files", "homes", user.UserId.ToString("N"));
        CopyFolder(old, Path.Combine(disk.FullName, "homes", user.UserId.ToString("N")));
        await SwitchInDatabaseAsync(factory, move, user.UserId, target);

        await RecoverAsync(factory);

        var finished = (await ListAsync(administrator)).Single();
        finished.GetProperty("state").GetString().Should().Be("done");
        finished.GetProperty("oldCopyKept").GetBoolean().Should().BeTrue();
        Directory.Exists(old).Should().BeFalse();
        Directory.Exists(Path.Combine(factory.DataDirectory, "files", ".moved", move.ToString("N"))).Should().BeTrue();
    }

    [Fact]
    public async Task RemoveLocation_WhileAMoveToItIsUnderWay_Answers409()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        var target = await AddLocationAsync(administrator);
        await InsertRunningMoveAsync(factory, user.UserId, target);

        using var response = await administrator.DeleteAsync($"/api/admin/storage-locations/{target}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task RemoveLocation_WhenOnlyEndedMovesNameIt_RemovesTheLocationAndThatHistory()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        var target = await AddLocationAsync(administrator);
        var move = await InsertRunningMoveAsync(factory, user.UserId, target);
        (await administrator.PostAsync($"{Moves}/{move}/cancel", null, Token)).Dispose();

        using var response = await administrator.DeleteAsync($"/api/admin/storage-locations/{target}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ListAsync(administrator)).Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveOldCopy_WhenTheMoveIsNotDone_Answers409()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        var move = await InsertRunningMoveAsync(factory, user.UserId, await AddLocationAsync(administrator));

        using var response = await administrator.DeleteAsync($"{Moves}/{move}/old-copy", Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Cancel_WhenTheMoveHasEnded_Answers409()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        (await administrator.PostAsync($"/api/admin/users/{user.UserId}/home/move", new { locationId = await AddLocationAsync(administrator) }, Token)).Dispose();
        var move = await WaitUntilFinishedAsync(administrator);

        using var response = await administrator.PostAsync($"{Moves}/{move.GetProperty("id").GetGuid()}/cancel", null, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Move_WhileAWriteIsStillRunning_WaitsForItAndCopiesWhatItWrote()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        var lease = factory.Services.GetRequiredService<HomeWriteLeases>().TryEnter(user.UserId);

        (await administrator.PostAsync($"/api/admin/users/{user.UserId}/home/move", new { locationId = await AddLocationAsync(administrator) }, Token)).Dispose();
        await Task.Delay(500, Token);
        var waiting = (await ListAsync(administrator)).Single().GetProperty("state").GetString();
        await File.WriteAllTextAsync(Path.Combine(SourceHome(factory, user.UserId), "late.txt"), "published at the end of the upload", Token);
        lease?.Dispose();
        var move = await WaitUntilFinishedAsync(administrator);

        lease.Should().NotBeNull();
        waiting.Should().Be("copying");
        move.GetProperty("state").GetString().Should().Be("done");
        File.Exists(Path.Combine(TargetHome(user.UserId), "late.txt")).Should().BeTrue();
    }

    [Fact]
    public async Task Move_WhenTheHomeFolderIsALink_FailsAndNamesTheLink()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        var home = SourceHome(factory, user.UserId);
        var outside = Path.Combine(disk.FullName, "outside");
        Directory.Move(home, outside);
        await DirectoryLink.CreateAsync(home, outside, Token);
        try
        {
            (await administrator.PostAsync($"/api/admin/users/{user.UserId}/home/move", new { locationId = await AddLocationAsync(administrator) }, Token)).Dispose();
            var move = await WaitUntilFinishedAsync(administrator);

            move.GetProperty("state").GetString().Should().Be("failed");
            move.GetProperty("error").GetString().Should().Contain("link");
            Directory.Exists(TargetHome(user.UserId)).Should().BeFalse();
        }
        finally
        {
            Directory.Delete(home);
        }
    }

    [Fact]
    public async Task Move_WhenAnEmptyFolderWaitsInTheTarget_UsesIt()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        var target = await AddLocationAsync(administrator);
        Directory.CreateDirectory(TargetHome(user.UserId));

        (await administrator.PostAsync($"/api/admin/users/{user.UserId}/home/move", new { locationId = target }, Token)).Dispose();
        var move = await WaitUntilFinishedAsync(administrator);

        move.GetProperty("state").GetString().Should().Be("done");
        File.Exists(Path.Combine(TargetHome(user.UserId), "a.txt")).Should().BeTrue();
    }

    [Fact]
    public async Task Recover_WhenTheSwitchStoppedAfterTheRename_PutsTheCopyBackAndMovesAgain()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        var id = await InsertRunningMoveAsync(factory, user.UserId, await AddLocationAsync(administrator));
        CopyFolder(SourceHome(factory, user.UserId), TargetHome(user.UserId));

        // Left just before the rename.
        Directory.CreateDirectory(Path.Combine(disk.FullName, ".moves"));
        await File.WriteAllTextAsync(Path.Combine(disk.FullName, ".moves", id.ToString("N") + ".switching"), string.Empty, Token);

        await RecoverAsync(factory);
        var move = await WaitUntilFinishedAsync(administrator);

        move.GetProperty("state").GetString().Should().Be("done");
        Directory.GetFiles(TargetHome(user.UserId)).Select(Path.GetFileName).Should().Equal("a.txt");
    }

    // The server stopped while the move still waited for an upload: nothing had been looked at in the new place.
    [Fact]
    public async Task Recover_WhenAFolderWasAlreadyInTheNewPlace_LeavesItAndRefusesTheMove()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        await InsertRunningMoveAsync(factory, user.UserId, await AddLocationAsync(administrator));
        Directory.CreateDirectory(TargetHome(user.UserId));
        await File.WriteAllTextAsync(Path.Combine(TargetHome(user.UserId), "older.txt"), "from an earlier move", Token);

        await RecoverAsync(factory);
        var move = await WaitUntilFinishedAsync(administrator);

        move.GetProperty("state").GetString().Should().Be("failed");
        File.Exists(Path.Combine(TargetHome(user.UserId), "older.txt")).Should().BeTrue();
    }

    [Fact]
    public async Task Recover_WhenTheOldFolderWasAlreadySetAside_ReportsTheOldCopyAsKept()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        var target = await AddLocationAsync(administrator);
        var move = await InsertRunningMoveAsync(factory, user.UserId, target);
        CopyFolder(SourceHome(factory, user.UserId), TargetHome(user.UserId));
        await SwitchInDatabaseAsync(factory, move, user.UserId, target);
        var aside = Path.Combine(factory.DataDirectory, "files", ".moved", move.ToString("N"));
        Directory.CreateDirectory(Path.GetDirectoryName(aside)!);
        Directory.Move(SourceHome(factory, user.UserId), aside);

        await RecoverAsync(factory);

        (await ListAsync(administrator)).Single().GetProperty("oldCopyKept").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task RemoveOldCopy_WhenTheSetAsideFolderIsALink_RefusesAndDeletesNothing()
    {
        using var factory = Factory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var user = await ShareTestSession.SignInAsync(factory, "alice");
        (await user.UploadAsync("a.txt")).Dispose();
        (await administrator.PostAsync($"/api/admin/users/{user.UserId}/home/move", new { locationId = await AddLocationAsync(administrator) }, Token)).Dispose();
        var move = await WaitUntilFinishedAsync(administrator);
        var moved = Path.Combine(factory.DataDirectory, "files", ".moved");
        var elsewhere = Path.Combine(disk.FullName, "elsewhere");
        Directory.Move(moved, elsewhere);
        await DirectoryLink.CreateAsync(moved, elsewhere, Token);
        try
        {
            using var response = await administrator.DeleteAsync($"{Moves}/{move.GetProperty("id").GetGuid()}/old-copy", Token);

            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            Directory.GetDirectories(elsewhere).Should().ContainSingle();
        }
        finally
        {
            Directory.Delete(moved);
        }
    }

    [Fact]
    public async Task List_WhenCalledByAUser_Answers403()
    {
        using var factory = Factory();
        using var user = await ShareTestSession.SignInAsync(factory, "alice");

        using var response = await user.Api.Client.GetAsync(new Uri(Moves, UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    public void Dispose() => disk.Delete(recursive: true);

    private static TidholdServerFactory Factory(Action<IServiceCollection>? configureServices = null) =>
        new(configureServices: configureServices);

    private static async Task<ShareTestSession> SignInAsync(TidholdServerFactory factory, string userName)
    {
        var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(userName, AccountSeeder.Password, Token)).Dispose();
        return new ShareTestSession(session, Guid.Empty);
    }

    private static async Task<JsonElement[]> ListAsync(ApiSession administrator) =>
        [.. (await administrator.Client.GetFromJsonAsync<JsonElement>(Moves, Token)).GetProperty("moves").EnumerateArray()];

    private static async Task<JsonElement> WaitUntilFinishedAsync(ApiSession administrator)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            var move = (await ListAsync(administrator)).Single();
            if (move.GetProperty("state").GetString() is "done" or "failed" or "cancelled")
            {
                return move;
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The move did not finish within 15 seconds.");
    }

    // A move the worker never picks up: only queued moves are started, and a running one is reset only when the server starts.
    private static async Task<Guid> InsertRunningMoveAsync(TidholdServerFactory factory, Guid userId, Guid target)
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        var home = await database.UserHomes.SingleAsync(entry => entry.UserId == userId, Token);
        var move = new HomeMove
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            SourceLocationId = home.LocationId,
            SourceFolder = home.Folder,
            TargetLocationId = target,
            State = HomeMoveState.Copying,
            RequestedAt = DateTimeOffset.UtcNow,
        };
        database.HomeMoves.Add(move);
        await database.SaveChangesAsync(Token);
        return move.Id;
    }

    // The recovery the worker runs at start, followed by the signal a new request would give.
    private static async Task RecoverAsync(TidholdServerFactory factory)
    {
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<HomeMoveExecutor>().RecoverAsync(Token);
        }

        factory.Services.GetRequiredService<HomeMoveQueue>().Notify();
    }

    private static async Task SwitchInDatabaseAsync(TidholdServerFactory factory, Guid moveId, Guid userId, Guid target)
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        await database.HomeMoves.Where(move => move.Id == moveId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(move => move.State, HomeMoveState.Switched), Token);
        await database.UserHomes.Where(home => home.UserId == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(home => home.LocationId, target), Token);
    }

    private static string SourceHome(TidholdServerFactory factory, Guid userId) => Path.Combine(factory.DataDirectory, "files", "homes", userId.ToString("N"));

    private string TargetHome(Guid userId) => Path.Combine(disk.FullName, "homes", userId.ToString("N"));

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }
    }

    private async Task<Guid> AddLocationAsync(ApiSession administrator)
    {
        using var response = await administrator.PostAsync("/api/admin/storage-locations", new { name = "Second disk", rootPath = disk.FullName }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetGuid();
    }

    private sealed class SettableFreeSpaceReader : IFreeSpaceReader
    {
        public long AvailableBytes { get; set; } = long.MaxValue / 2;

        public long? GetAvailableBytes(string directory) => AvailableBytes;
    }
}
