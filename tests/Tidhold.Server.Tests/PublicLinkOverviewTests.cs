using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Tidhold.Server.Tests;

/// <summary>The page of every public link of an account: expired links included, expiry moved, links of others never seen (T43).</summary>
public sealed class PublicLinkOverviewTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Overview_WhenTheOwnerHasAShareLinkADropLinkAndAnExpiredLink_ListsThemAllWithTheirState()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new TidholdServerFactory(configureServices: services => services.AddSingleton<TimeProvider>(clock));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("old.pdf", [1]);
        await ana.UploadFileAsync("report.pdf", [1]);
        await ana.CreateFolderAsync("Party");
        await ana.LinkAsync("report.pdf", password: "long enough", downloadLimit: 3, expiresAt: clock.GetUtcNow().AddDays(1));
        await DropLinkAsync(ana, "Party", clock.GetUtcNow().AddDays(2));
        // Made last: making a link removes the expired links of its owner.
        await ana.LinkAsync("old.pdf", expiresAt: clock.GetUtcNow().AddMinutes(1));
        clock.Advance(TimeSpan.FromMinutes(2));

        var overview = await ana.GetJsonAsync("/api/links/overview");

        var links = overview.GetProperty("links").EnumerateArray().ToList();
        links.Select(link => link.GetProperty("path").GetString()).Should().Equal("Party", "report.pdf", "old.pdf");
        links.Select(link => link.GetProperty("expired").GetBoolean()).Should().Equal(false, false, true);
        links[0].GetProperty("isDrop").GetBoolean().Should().BeTrue();
        links[0].GetProperty("isFolder").GetBoolean().Should().BeTrue();
        links[1].GetProperty("hasPassword").GetBoolean().Should().BeTrue();
        links[1].GetProperty("downloadLimit").GetInt32().Should().Be(3);
        links[1].TryGetProperty("token", out _).Should().BeFalse();
        overview.GetProperty("truncated").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Overview_WhenAnotherAccountHasLinks_DoesNotListThem()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.UploadFileAsync("report.pdf", [1]);
        await ana.LinkAsync("report.pdf");

        var overview = await bob.GetJsonAsync("/api/links/overview");

        overview.GetProperty("links").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Overview_WhenThereAreMoreLinksThanTheSetting_KeepsTheLatestExpiriesAndSaysSo()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:PublicLinks:MaximumListedLinks"] = "2" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        foreach (var days in new[] { 1, 3, 2 })
        {
            await ana.LinkAsync("report.pdf", expiresAt: DateTimeOffset.UtcNow.AddDays(days));
        }

        var overview = await ana.GetJsonAsync("/api/links/overview");

        var expiries = overview.GetProperty("links").EnumerateArray().Select(link => link.GetProperty("expiresAt").GetDateTimeOffset()).ToList();
        expiries.Should().HaveCount(2);
        expiries.Should().BeInDescendingOrder();
        expiries[1].Should().BeAfter(DateTimeOffset.UtcNow.AddDays(1.5));
        overview.GetProperty("truncated").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Extend_WhenTheOwnerGivesALaterExpiry_MovesTheExpiryAndTheLinkStillOpens()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new TidholdServerFactory(configureServices: services => services.AddSingleton<TimeProvider>(clock));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf", expiresAt: clock.GetUtcNow().AddMinutes(1));
        var id = await OnlyLinkIdAsync(ana);
        var later = clock.GetUtcNow().AddDays(10);

        using var response = await ExtendAsync(ana, id, later);
        clock.Advance(TimeSpan.FromMinutes(2));
        using var visitor = PublicLinkTestClient.Visitor(factory);
        using var page = await visitor.OpenAsync(token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await OnlyLinkAsync(ana)).GetProperty("expiresAt").GetDateTimeOffset().Should().BeCloseTo(later, TimeSpan.FromSeconds(1));
        page.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Extend_WhenTheLinkExpired_OpensItAgain()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new TidholdServerFactory(configureServices: services => services.AddSingleton<TimeProvider>(clock));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf", expiresAt: clock.GetUtcNow().AddMinutes(1));
        var id = await OnlyLinkIdAsync(ana);
        clock.Advance(TimeSpan.FromMinutes(2));

        using var response = await ExtendAsync(ana, id, clock.GetUtcNow().AddDays(1));
        using var visitor = PublicLinkTestClient.Visitor(factory);
        using var page = await visitor.OpenAsync(token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await OnlyLinkAsync(ana)).GetProperty("expired").GetBoolean().Should().BeFalse();
        page.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Extend_WhenTheLinkBelongsToAnotherAccount_Answers404AndLeavesItAlone()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.UploadFileAsync("report.pdf", [1]);
        var expiry = DateTimeOffset.UtcNow.AddDays(1);
        await ana.LinkAsync("report.pdf", expiresAt: expiry);
        var id = await OnlyLinkIdAsync(ana);

        using var byOther = await ExtendAsync(bob, id, DateTimeOffset.UtcNow.AddDays(30));
        using var unknown = await ExtendAsync(bob, Guid.NewGuid(), DateTimeOffset.UtcNow.AddDays(30));

        byOther.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await byOther.ReadJsonAsync(Token)).GetProperty("title").GetString().Should().Be((await unknown.ReadJsonAsync(Token)).GetProperty("title").GetString());
        (await OnlyLinkAsync(ana)).GetProperty("expiresAt").GetDateTimeOffset().Should().BeCloseTo(expiry, TimeSpan.FromSeconds(1));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(91)]
    public async Task Extend_WhenTheExpiryIsPastOrBeyondTheMaximum_Answers400(int days)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        await ana.LinkAsync("report.pdf");
        var id = await OnlyLinkIdAsync(ana);

        using var response = await ExtendAsync(ana, id, DateTimeOffset.UtcNow.AddDays(days));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Extend_WhenTheTargetWasDeletedOutsideTidhold_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        await ana.LinkAsync("report.pdf");
        var id = await OnlyLinkIdAsync(ana);
        File.Delete(Path.Combine(factory.DataDirectory, "files", "homes", ana.UserId.ToString("N"), "report.pdf"));

        using var response = await ExtendAsync(ana, id, DateTimeOffset.UtcNow.AddDays(5));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Extend_WhenAnExpiredLinkWouldGoOverTheLinksAllowed_Answers409()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new TidholdServerFactory(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:PublicLinks:MaximumLinksPerUser"] = "1" },
            services => services.AddSingleton<TimeProvider>(clock));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("old.pdf", [1]);
        await ana.UploadFileAsync("report.pdf", [1]);
        await ana.LinkAsync("old.pdf", expiresAt: clock.GetUtcNow().AddMinutes(1));
        var expired = await OnlyLinkIdAsync(ana);
        clock.Advance(TimeSpan.FromMinutes(2));
        await AddActiveLinkInDatabaseAsync(factory, ana.UserId, "report.pdf", clock.GetUtcNow().AddDays(1));

        using var response = await ExtendAsync(ana, expired, clock.GetUtcNow().AddDays(1));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Extend_WhenTheOwnerWasToldOfTheExpiry_LetsTheNoticeComeAgain()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        await ana.LinkAsync("report.pdf");
        var id = await OnlyLinkIdAsync(ana);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<Data.TidholdDbContext>();
            var link = await database.PublicLinks.SingleAsync(entry => entry.Id == id, Token);
            link.ExpiryNoticeAt = DateTimeOffset.UtcNow;
            await database.SaveChangesAsync(Token);
        }

        using var response = await ExtendAsync(ana, id, DateTimeOffset.UtcNow.AddDays(20));

        await using var check = factory.Services.CreateAsyncScope();
        var stored = await check.ServiceProvider.GetRequiredService<Data.TidholdDbContext>().PublicLinks.SingleAsync(entry => entry.Id == id, Token);
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        stored.ExpiryNoticeAt.Should().BeNull();
    }

    private static Task<HttpResponseMessage> ExtendAsync(ShareTestSession owner, Guid id, DateTimeOffset expiresAt) =>
        owner.Api.PutAsync($"/api/links/{id}/expiry", new { expiresAt }, Token);

    private static async Task<JsonElement> OnlyLinkAsync(ShareTestSession owner) =>
        (await owner.GetJsonAsync("/api/links/overview")).GetProperty("links").EnumerateArray().Should().ContainSingle().Subject;

    private static async Task<Guid> OnlyLinkIdAsync(ShareTestSession owner) =>
        (await owner.LinksAsync()).EnumerateArray().Should().ContainSingle().Subject.GetProperty("id").GetGuid();

    private static async Task DropLinkAsync(ShareTestSession owner, string path, DateTimeOffset expiresAt)
    {
        using var response = await owner.CreateLinkAsync(new { path, expiresAt, drop = true });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    // Making a link through the API removes the expired links of its owner: the active one is written directly beside the expired one.
    private static async Task AddActiveLinkInDatabaseAsync(TidholdServerFactory factory, Guid ownerId, string path, DateTimeOffset expiresAt)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<Data.TidholdDbContext>();
        database.PublicLinks.Add(new Data.PublicLink
        {
            Id = Guid.NewGuid(),
            OwnerId = ownerId,
            Path = path,
            TokenHash = Guid.NewGuid().ToByteArray(),
            CreatedAt = DateTimeOffset.UtcNow,
            ExpiresAt = expiresAt,
        });
        await database.SaveChangesAsync(Token);
    }
}
