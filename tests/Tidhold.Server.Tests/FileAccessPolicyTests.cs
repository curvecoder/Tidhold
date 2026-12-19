using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

public sealed class FileAccessPolicyTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Authorize_WhenTheUserHasNoHomeYet_CreatesItInTheDefaultLocation()
    {
        using var factory = new TidholdServerFactory();
        var userId = await factory.CreateUserAsync("ana");

        var decision = await AuthorizeAsync(factory, userId, string.Empty);

        var home = Path.Combine(factory.DataDirectory, "files", "homes", userId.ToString("N"));
        decision.Refusal.Should().BeNull();
        FullPathOf(decision).Should().Be(home);
        Directory.Exists(home).Should().BeTrue();
    }

    [Fact]
    public async Task Authorize_WhenThePathHasSegments_ResolvesItUnderTheHome()
    {
        using var factory = new TidholdServerFactory();
        var userId = await factory.CreateUserAsync("ana");

        var decision = await AuthorizeAsync(factory, userId, "Photos/2026");

        FullPathOf(decision).Should().Be(Path.Combine(factory.DataDirectory, "files", "homes", userId.ToString("N"), "Photos", "2026"));
    }

    [Fact]
    public async Task Authorize_WhenTwoUsersAsk_GivesEachTheirOwnHome()
    {
        using var factory = new TidholdServerFactory();
        var ana = await AuthorizeAsync(factory, await factory.CreateUserAsync("ana"), string.Empty);
        var bob = await AuthorizeAsync(factory, await factory.CreateUserAsync("bob"), string.Empty);

        FullPathOf(ana).Should().NotBe(FullPathOf(bob));
    }

    [Fact]
    public async Task Authorize_WhenAFolderOfThePathIsALink_RefusesIt()
    {
        using var factory = new TidholdServerFactory();
        var userId = await factory.CreateUserAsync("ana");
        var home = FullPathOf(await AuthorizeAsync(factory, userId, string.Empty));
        var outside = Directory.CreateDirectory(Path.Combine(factory.DataDirectory, "outside")).FullName;
        var link = Path.Combine(home, "escape");
        await DirectoryLink.CreateAsync(link, outside, Token);
        try
        {
            var decision = await AuthorizeAsync(factory, userId, "escape/secret.txt");

            decision.Grant.Should().BeNull();
            decision.Refusal.Should().Be(FileAccessRefusal.LinkInPath);
        }
        finally
        {
            // Removes the link only; a recursive delete of the data directory refuses to walk through it.
            Directory.Delete(link);
        }
    }

    [Fact]
    public async Task Authorize_WhenTheLocationFolderIsGone_ReportsTheLocationUnavailable()
    {
        using var factory = new TidholdServerFactory();
        var userId = await factory.CreateUserAsync("ana");
        await AuthorizeAsync(factory, userId, string.Empty);
        Directory.Delete(Path.Combine(factory.DataDirectory, "files"), recursive: true);

        var decision = await AuthorizeAsync(factory, userId, string.Empty);

        decision.Refusal.Should().Be(FileAccessRefusal.LocationUnavailable);
        Directory.Exists(Path.Combine(factory.DataDirectory, "files")).Should().BeFalse("an unavailable location must not be recreated empty");
    }

    private static string FullPathOf(FileAccessDecision decision) =>
        decision.Grant?.FullPath ?? throw new InvalidOperationException($"Access refused: {decision.Refusal}.");

    private static async Task<FileAccessDecision> AuthorizeAsync(TidholdServerFactory factory, Guid userId, string path)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var policy = scope.ServiceProvider.GetRequiredService<FileAccessPolicy>();
        var rules = scope.ServiceProvider.GetRequiredService<FileNameRules>();
        var relative = RelativePath.Parse(path, rules).Path ?? throw new InvalidOperationException($"Invalid test path {path}.");
        return await policy.AuthorizeAsync(userId, FileSpace.Home, relative, Token);
    }
}
