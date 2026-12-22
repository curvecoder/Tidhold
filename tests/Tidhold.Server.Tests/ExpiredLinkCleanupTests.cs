using System.Net;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Data;
using Tidhold.Server.Links;

namespace Tidhold.Server.Tests;

/// <summary>Expired public links deleted in the background once they have stayed listed for the retention (T46, ADR 0047).</summary>
public sealed class ExpiredLinkCleanupTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PurgeExpired_WhenLinksExpiredLongerAgoThanTheRetention_DeletesThemInBatchesAndKeepsTheOthers()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = Factory(clock, ("ExpiredLinkRetention", "30.00:00:00"), ("ExpiredLinkCleanupBatchSize", "1"));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var now = clock.GetUtcNow();
        await SeedAsync(factory, ana.UserId, ("long ago.pdf", now.AddDays(-90)), ("last month.pdf", now.AddDays(-31)), ("last week.pdf", now.AddDays(-7)), ("working.pdf", now.AddDays(3)));

        await PurgeAsync(factory);

        (await PathsAsync(factory)).Should().BeEquivalentTo("last week.pdf", "working.pdf");
    }

    [Fact]
    public async Task PurgeExpired_WhenADropLinkIsDeleted_KeepsTheFilesItReceived()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = Factory(clock);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        await ana.UploadFileAsync("Party/photo.jpg", [1, 2, 3]);
        await SeedAsync(factory, ana.UserId, ("Party", clock.GetUtcNow().AddDays(-60)), drop: true);

        await PurgeAsync(factory);

        (await PathsAsync(factory)).Should().BeEmpty();
        File.Exists(Path.Combine(factory.DataDirectory, "files", "homes", ana.UserId.ToString("N"), "Party", "photo.jpg")).Should().BeTrue();
    }

    [Fact]
    public async Task Create_WhenALinkOfTheOwnerExpiredWithinTheRetention_KeepsItListed()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = Factory(clock);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("old.pdf", [1]);
        await ana.UploadFileAsync("report.pdf", [1]);
        await ana.LinkAsync("old.pdf", expiresAt: clock.GetUtcNow().AddMinutes(1));
        clock.Advance(TimeSpan.FromMinutes(2));

        await ana.LinkAsync("report.pdf", expiresAt: clock.GetUtcNow().AddDays(1));

        (await PathsAsync(factory)).Should().BeEquivalentTo("old.pdf", "report.pdf");
    }

    [Fact]
    public async Task Create_WhenExpiredLinksAreStillListed_DoesNotCountThemAgainstTheLinksAllowed()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = Factory(clock, ("MaximumLinksPerUser", "1"));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("old.pdf", [1]);
        await ana.UploadFileAsync("report.pdf", [1]);
        await ana.LinkAsync("old.pdf", expiresAt: clock.GetUtcNow().AddMinutes(1));
        clock.Advance(TimeSpan.FromMinutes(2));

        using var response = await ana.CreateLinkAsync(new { path = "report.pdf", expiresAt = clock.GetUtcNow().AddDays(1) });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public void Start_WhenTheServerRuns_CleansExpiredLinksInTheBackground()
    {
        using var factory = new TidholdServerFactory();

        var workers = factory.Services.GetServices<IHostedService>();

        workers.OfType<ExpiredLinkCleanupWorker>().Should().ContainSingle();
    }

    [Theory]
    [InlineData("ExpiredLinkRetention", "-1.00:00:00")]
    [InlineData("ExpiredLinkRetention", "3651.00:00:00")]
    [InlineData("ExpiredLinkCleanupInterval", "00:00:10")]
    [InlineData("ExpiredLinkCleanupBatchSize", "0")]
    public void Start_WhenACleanupSettingIsOutOfRange_FailsNamingIt(string name, string value)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { [$"Tidhold:PublicLinks:{name}"] = value });

        var start = () => factory.Services;

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().Which.Message.Should().Contain($"Tidhold:PublicLinks:{name}");
    }

    private static TidholdServerFactory Factory(FakeTimeProvider clock, params (string Name, string Value)[] settings) => new(
        settings.ToDictionary(setting => $"Tidhold:PublicLinks:{setting.Name}", setting => setting.Value, StringComparer.Ordinal),
        services => services.AddSingleton<TimeProvider>(clock));

    private static Task SeedAsync(TidholdServerFactory factory, Guid ownerId, params (string Path, DateTimeOffset ExpiresAt)[] links) =>
        SeedAsync(factory, ownerId, links, drop: false);

    private static Task SeedAsync(TidholdServerFactory factory, Guid ownerId, (string Path, DateTimeOffset ExpiresAt) link, bool drop) =>
        SeedAsync(factory, ownerId, [link], drop);

    private static async Task SeedAsync(TidholdServerFactory factory, Guid ownerId, (string Path, DateTimeOffset ExpiresAt)[] links, bool drop)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        database.PublicLinks.AddRange(links.Select(link => new PublicLink
        {
            Id = Guid.NewGuid(),
            OwnerId = ownerId,
            Path = link.Path,
            IsFolder = drop,
            IsDrop = drop,
            DropLimitBytes = drop ? 1_000_000 : null,
            TokenHash = Guid.NewGuid().ToByteArray(),
            CreatedAt = link.ExpiresAt.AddDays(-7),
            ExpiresAt = link.ExpiresAt.ToUniversalTime(),
        }));
        await database.SaveChangesAsync(Token);
    }

    private static async Task PurgeAsync(TidholdServerFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ExpiredLinkPurger>().PurgeExpiredAsync(Token);
    }

    private static async Task<List<string>> PathsAsync(TidholdServerFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().PublicLinks.Select(link => link.Path).ToListAsync(Token);
    }
}
