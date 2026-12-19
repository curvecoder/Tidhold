using System.Net;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>The search users run to find people and groups to share with (ADR 0009).</summary>
public sealed class DirectoryTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Search_WhenTheQueryMatches_ReturnsActiveUsersAndGroupsButNotTheCaller()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "anabel");
        var bob = await factory.CreateUserAsync("anatole");
        var gone = await factory.CreateUserAsync("anais");
        await factory.DisableAsync(gone);
        await factory.CreateGroupAsync("Anagrams", ana.UserId);
        await factory.CreateGroupAsync("Anatomy");
        await factory.CreateUserAsync("zoe");

        var found = await ana.GetJsonAsync("/api/directory?query=ana");

        found.GetProperty("users").EnumerateArray().Select(user => user.GetProperty("id").GetGuid()).Should().Equal(bob);
        found.GetProperty("groups").EnumerateArray().Select(group => group.GetProperty("name").GetString()).Should().Equal("Anagrams");
    }

    [Fact]
    public async Task Search_WhenTheQueryIsTooShort_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        using var response = await ana.Api.Client.GetAsync(new Uri("/api/directory?query=a", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Search_WhenMoreMatchThanTheLimit_ReturnsTheLimit()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Shares:DirectoryMaximumResults"] = "2" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        foreach (var name in new[] { "user1", "user2", "user3" })
        {
            await factory.CreateUserAsync(name);
        }

        var found = await ana.GetJsonAsync("/api/directory?query=user");

        found.GetProperty("users").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task Search_WhenSignedOut_Answers401()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/directory?query=ana", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Search_WhenAUserIsFound_LeavesOutTheirSignInName()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await factory.CreateUserAsync("bobby");

        var found = await ana.GetJsonAsync("/api/directory?query=bob");

        found.GetProperty("users")[0].TryGetProperty("userName", out _).Should().BeFalse();
    }

    [Fact]
    public async Task Search_WhenTheTextIsInsideANameOrALogin_MatchesOnlyNameStartsAndWholeLogins()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var middle = await factory.CreateUserAsync("xbobx");
        var exact = await factory.CreateUserAsync("bob");

        var found = await ana.GetJsonAsync("/api/directory?query=bob");

        found.GetProperty("users").EnumerateArray().Select(user => user.GetProperty("id").GetGuid()).Should().Equal(exact);
        middle.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Search_WhenTooManySearchesComeFromOneUser_Answers429()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Shares:DirectorySearchLimit"] = "2" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        (await ana.Api.Client.GetAsync(new Uri("/api/directory?query=ab", UriKind.Relative), Token)).Dispose();
        (await ana.Api.Client.GetAsync(new Uri("/api/directory?query=ab", UriKind.Relative), Token)).Dispose();
        using var third = await ana.Api.Client.GetAsync(new Uri("/api/directory?query=ab", UriKind.Relative), Token);

        third.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

}
