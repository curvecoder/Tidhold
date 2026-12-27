using System.Net;
using System.Text;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

/// <summary>
/// Versions before 0.11 ran without ICU, where Normalize leaves accents as sent: a name written decomposed (macOS) was
/// stored decomposed, on disk and in the rows that name it. Composed names are now the only ones the server asks for.
/// </summary>
public sealed class ComposedNamesUpgradeTests
{
    private const string DecomposedFolder = "Cafe\u0301";
    private const string DecomposedFile = "re\u0301sume\u0301.txt";
    private const string ComposedFolder = "Caf\u00e9";
    private const string ComposedFile = "r\u00e9sum\u00e9.txt";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ComposeOnce_WhenNamesAreDecomposed_RenamesThemAndTheRowsThatNameThem()
    {
        using var factory = new TidholdServerFactory();
        var (session, userId, home) = await SignedInHomeAsync(factory, "ana");
        using (session)
        {
            Directory.CreateDirectory(Path.Combine(home, DecomposedFolder));
            await File.WriteAllTextAsync(Path.Combine(home, DecomposedFolder, DecomposedFile), "cv", Token);
            await InsertRowsAsync(factory, userId, $"{DecomposedFolder}/{DecomposedFile}");
            ForgetEarlierRun(factory);

            (await RunAsync(factory)).Should().BeTrue();

            Directory.EnumerateFileSystemEntries(home).Select(Path.GetFileName).Should().Equal(ComposedFolder);
            Directory.EnumerateFiles(Path.Combine(home, ComposedFolder)).Select(Path.GetFileName).Should().Equal(ComposedFile);
            var paths = await StoredPathsAsync(factory);
            paths.Should().AllSatisfy(path => path.Should().Be($"{ComposedFolder}/{ComposedFile}"));
            using var download = await session.Client.GetAsync(new Uri($"/api/files/content?path={Uri.EscapeDataString($"{ComposedFolder}/{ComposedFile}")}", UriKind.Relative), Token);
            download.StatusCode.Should().Be(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task ComposeOnce_WhenTheComposedNameIsTaken_KeepsBothFilesAndLogsAWarning()
    {
        var logs = new CollectingLoggerProvider();
        using var factory = new TidholdServerFactory(configureServices: services => services.AddSingleton<ILoggerProvider>(logs));
        var (session, _, home) = await SignedInHomeAsync(factory, "ana");
        using (session)
        {
            await File.WriteAllTextAsync(Path.Combine(home, DecomposedFile), "decomposed", Token);
            await File.WriteAllTextAsync(Path.Combine(home, ComposedFile), "composed", Token);
            ForgetEarlierRun(factory);

            await RunAsync(factory);

            Directory.EnumerateFiles(home).Select(Path.GetFileName).Should().BeEquivalentTo(DecomposedFile, ComposedFile);
            (await File.ReadAllTextAsync(Path.Combine(home, ComposedFile), Token)).Should().Be("composed");
            logs.Entries.Should().Contain(entry => entry.Level == LogLevel.Warning && entry.Message.Contains(DecomposedFile, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task ComposeOnce_AfterAFirstRun_DoesNotWalkTheFilesAgain()
    {
        using var factory = new TidholdServerFactory();
        var (session, _, home) = await SignedInHomeAsync(factory, "ana");
        using (session)
        {
            await RunAsync(factory);
            await File.WriteAllTextAsync(Path.Combine(home, DecomposedFile), "cv", Token);

            (await RunAsync(factory)).Should().BeFalse();

            Directory.EnumerateFiles(home).Select(Path.GetFileName).Should().Equal(DecomposedFile);
        }
    }

    [Fact]
    public async Task ComposeOnce_WhenADiskIsAway_LeavesItsRowsAndComesBackToIt()
    {
        using var factory = new TidholdServerFactory();
        var (session, userId, home) = await SignedInHomeAsync(factory, "ana");
        using (session)
        {
            await InsertRowsAsync(factory, userId, DecomposedFile);
            await File.WriteAllTextAsync(Path.Combine(home, DecomposedFile), "cv", Token);
            ForgetEarlierRun(factory);
            var root = Path.GetDirectoryName(Path.GetDirectoryName(home)) ?? string.Empty;
            Directory.Move(root, root + ".away");

            await RunAsync(factory);
            var whileAway = await StoredPathsAsync(factory);
            Directory.Move(root + ".away", root);
            await RunAsync(factory);

            whileAway.Should().AllBe(DecomposedFile, "the files still have these names");
            Directory.EnumerateFiles(home).Select(Path.GetFileName).Should().Equal(ComposedFile);
            (await StoredPathsAsync(factory)).Should().AllBe(ComposedFile);
        }
    }

    // The server composed names at its start, before these files existed: this puts it back as an upgraded server finds it.
    private static void ForgetEarlierRun(TidholdServerFactory factory) =>
        File.Delete(Path.Combine(factory.DataDirectory, ComposedNamesUpgrade.DoneMarker));

    private static async Task<bool> RunAsync(TidholdServerFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ComposedNamesUpgrade>().ComposeOnceAsync(Token);
    }

    private static async Task<(ApiSession Session, Guid UserId, string Home)> SignedInHomeAsync(TidholdServerFactory factory, string userName)
    {
        var userId = await factory.CreateUserAsync(userName);
        var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(userName, AccountSeeder.Password, Token)).Dispose();
        (await session.Client.GetAsync(new Uri("/api/files/list?path=", UriKind.Relative), Token)).Dispose();
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        var userHome = await database.UserHomes.SingleAsync(entry => entry.UserId == userId, Token);
        var location = await database.StorageLocations.SingleAsync(entry => entry.Id == userHome.LocationId, Token);
        return (session, userId, Path.Combine(location.RootPath, userHome.Folder));
    }

    private static async Task InsertRowsAsync(TidholdServerFactory factory, Guid userId, string path)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        var locationId = (await database.UserHomes.SingleAsync(entry => entry.UserId == userId, Token)).LocationId;
        var now = DateTimeOffset.UtcNow;
        database.Shares.Add(new Share { Id = Guid.NewGuid(), OwnerId = userId, Path = path, CreatedAt = now });
        database.PublicLinks.Add(new PublicLink { Id = Guid.NewGuid(), OwnerId = userId, Path = path, TokenHash = Encoding.UTF8.GetBytes(Guid.NewGuid().ToString()), CreatedAt = now, ExpiresAt = now.AddDays(1) });
        database.TrashItems.Add(new TrashItem { Id = Guid.NewGuid(), OwnerId = userId, LocationId = locationId, Path = path, Name = DecomposedFile, Size = 2, DeletedBy = "ana", DeletedAt = now });
        database.FileVersions.Add(new FileVersion { Id = Guid.NewGuid(), OwnerId = userId, LocationId = locationId, Path = path, Size = 2, ModifiedAt = now, ReplacedBy = "ana", ReplacedAt = now });
        await database.SaveChangesAsync(Token);
    }

    private static async Task<List<string>> StoredPathsAsync(TidholdServerFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        return
        [
            .. await database.Shares.Select(row => row.Path).ToListAsync(Token),
            .. await database.PublicLinks.Select(row => row.Path).ToListAsync(Token),
            .. await database.TrashItems.Select(row => row.Path).ToListAsync(Token),
            .. await database.FileVersions.Select(row => row.Path).ToListAsync(Token),
        ];
    }
}
