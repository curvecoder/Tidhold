using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Files;
using Xunit;

namespace Tidhold.Server.Tests;

/// <summary>Search by name in the home and in the folders shared with the user (ADR 0030).</summary>
public sealed class FileSearchTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Search_WhenANameHoldsTheText_ReturnsTheEntryWhateverTheCase()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Docs");
        (await ana.UploadAsync("Docs/Rapport-2026.txt")).Dispose();
        (await ana.UploadAsync("Docs/notes.txt")).Dispose();

        var answer = await ana.GetJsonAsync("/api/files/search?q=rapport");

        var result = answer.GetProperty("results").EnumerateArray().Should().ContainSingle().Subject;
        result.GetProperty("path").GetString().Should().Be("Docs/Rapport-2026.txt");
        result.GetProperty("isFolder").GetBoolean().Should().BeFalse();
        result.GetProperty("share").ValueKind.Should().Be(JsonValueKind.Null);
        answer.GetProperty("truncated").GetBoolean().Should().BeFalse();
    }

    [Theory]
    [InlineData("ete", "Été à la mer.txt")]
    [InlineData("ÉTÉ", "ete.txt")]
    [InlineData("garcon", "Garçon.txt")]
    [InlineData("a la m", "Été à la mer.txt")]
    public async Task Search_WhenOnlyTheAccentsDiffer_ReturnsTheEntry(string text, string name)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync(name)).Dispose();
        (await ana.UploadAsync("notes.txt")).Dispose();

        var answer = await ana.GetJsonAsync($"/api/files/search?q={Uri.EscapeDataString(text)}");

        answer.GetProperty("results").EnumerateArray().Should().ContainSingle().Which.GetProperty("name").GetString().Should().Be(name);
    }

    [Fact]
    public async Task Search_WhenAFolderMatches_ReturnsItAsAFolder()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vacances");

        var answer = await ana.GetJsonAsync("/api/files/search?q=vacan");

        answer.GetProperty("results")[0].GetProperty("isFolder").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Search_InAFolderSharedWithTheUser_ReturnsTheEntryWithItsShare()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Photos");
        (await ana.UploadAsync("Photos/plage.jpg")).Dispose();
        var share = await ana.ShareAsync("Photos");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();

        var answer = await bob.GetJsonAsync("/api/files/search?q=plage");

        var result = answer.GetProperty("results").EnumerateArray().Should().ContainSingle().Subject;
        result.GetProperty("share").GetGuid().Should().Be(share);
        result.GetProperty("shareName").GetString().Should().Be("Photos");
        result.GetProperty("path").GetString().Should().Be("plage.jpg");
    }

    [Fact]
    public async Task Search_ForAFileOfAnotherUserThatIsNotShared_ReturnsNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await ana.UploadAsync("secret.txt")).Dispose();

        var answer = await bob.GetJsonAsync("/api/files/search?q=secret");

        answer.GetProperty("results").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Search_WhenTheTextIsTooShort_Returns400()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        using var response = await ana.Api.Client.GetAsync(new Uri("/api/files/search?q=a", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Search_WhenMoreEntriesMatchThanItReturns_ReturnsTheMostAndSaysSo()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Search:MaximumResults"] = "2" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        foreach (var name in new[] { "note-1.txt", "note-2.txt", "note-3.txt" })
        {
            (await ana.UploadAsync(name)).Dispose();
        }

        var answer = await ana.GetJsonAsync("/api/files/search?q=note");

        answer.GetProperty("results").GetArrayLength().Should().Be(2);
        answer.GetProperty("truncated").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public void TryTake_WhenTheUserRunsTheMostSearchesAllowed_RefusesUntilOneEnds()
    {
        var slots = new SearchSlots();
        var user = Guid.NewGuid();
        var running = slots.TryTake(user, maximum: 1);

        var second = slots.TryTake(user, maximum: 1);
        var other = slots.TryTake(Guid.NewGuid(), maximum: 1);
        running?.Dispose();

        second.Should().BeNull();
        other.Should().NotBeNull();
        slots.TryTake(user, maximum: 1).Should().NotBeNull();
    }

    [Fact]
    public async Task Search_WhenTheUserRunsTheMostSearchesAllowed_Returns429()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var slots = factory.Services.GetRequiredService<SearchSlots>();
        using var first = slots.TryTake(ana.UserId, maximum: 3);
        using var second = slots.TryTake(ana.UserId, maximum: 3);
        using var third = slots.TryTake(ana.UserId, maximum: 3);

        using var response = await ana.Api.Client.GetAsync(new Uri("/api/files/search?q=note", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Search_WhenItReadsTheMostEntriesAllowed_StopsAndSaysSo()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Search:MaximumScannedEntries"] = "1" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("a-note.txt")).Dispose();
        (await ana.UploadAsync("b-note.txt")).Dispose();

        var answer = await ana.GetJsonAsync("/api/files/search?q=note");

        answer.GetProperty("truncated").GetBoolean().Should().BeTrue();
    }
}
