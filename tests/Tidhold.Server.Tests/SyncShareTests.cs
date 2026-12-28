using System.Net;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>What a synchronisation client reads and writes in what others share with its account (ADR 0067).</summary>
public sealed class SyncShareTests
{
    private const string Neighbour = "private.txt";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Shares_OfAnAccount_TellWhatItWasGivenAlone()
    {
        using var family = await StartAsync("read");
        (await family.Ana.UploadAsync("alone.txt")).Dispose();
        var file = await family.Ana.ShareAsync("alone.txt");
        (await family.Ana.GrantAsync(file, "user", family.Bob.UserId, "write")).EnsureSuccessStatusCode();
        await family.Ana.CreateFolderAsync("Secret");
        await family.Ana.ShareAsync("Secret");

        var shares = await JsonAsync(family.Device, "/dav-sync/shares");

        shares.EnumerateArray().Select(share => (Text(share, "name"), Text(share, "owner"), Text(share, "right"), share.GetProperty("isFile").GetBoolean()))
            .Should().BeEquivalentTo([("Team", "ana", "read", false), ("alone.txt", "ana", "write", true)]);
    }

    [Theory]
    [InlineData("read")]
    [InlineData("write")]
    public async Task Space_OfAShare_TellsTheRightAndSurvivesARename(string right)
    {
        using var family = await StartAsync(right);
        var before = await JsonAsync(family.Device, family.At("space"));
        (await family.Ana.MoveAsync("Team", "Club")).EnsureSuccessStatusCode();

        var after = await JsonAsync(family.Device, family.At("space"));

        Text(before, "right").Should().Be(right);
        Text(after, "space").Should().Be(Text(before, "space"));
        Text(await JsonAsync(family.Device, "/dav-sync/space"), "right").Should().Be("owner");
        Text(await JsonAsync(family.Device, "/dav-sync/space"), "space").Should().NotBe(Text(before, "space"));
    }

    [Fact]
    public async Task Digests_OfAFile_AreGivenOnlyInsideWhatIsShared()
    {
        using var family = await StartAsync("read");
        (await family.Ana.UploadAsync(Neighbour)).Dispose();

        var digests = await LinesAsync(family.Device, family.At("digests?path=plan.txt"));
        using var above = await family.Device.GetAsync(family.At("digests?path=" + Uri.EscapeDataString("../" + Neighbour)), Token);
        using var folder = await family.Device.GetAsync(family.At("digests?path=Deep"), Token);
        using var own = await family.Device.GetAsync("/dav-sync/digests?path=" + Neighbour, Token);

        digests[^1].GetProperty("complete").GetInt32().Should().Be(1);
        Text(digests[1], "sha256").Should().HaveLength(64);
        above.IsSuccessStatusCode.Should().BeFalse();
        folder.StatusCode.Should().Be(HttpStatusCode.NotFound);
        own.StatusCode.Should().Be(HttpStatusCode.NotFound, "the guest has no such file");
    }

    [Fact]
    public async Task Tree_OfAShare_ListsItsFolderFromItsTop()
    {
        using var family = await StartAsync("read");

        var tree = await LinesAsync(family.Device, family.At("tree"));

        tree[1..^1].Select(line => Text(line, "path")).Should().BeEquivalentTo("Deep", "Deep/a.txt", "plan.txt");
        tree[^1].GetProperty("complete").GetInt32().Should().Be(3);
    }

    [Fact]
    public async Task Changes_OfAShare_TellThoseOfItsFolderAlone()
    {
        using var family = await StartAsync("read");
        var cursor = Text((await LinesAsync(family.Device, family.At("tree")))[0], "cursor");
        (await family.Ana.UploadAsync("Team/new.txt")).Dispose();
        (await family.Ana.UploadAsync("outside.txt")).Dispose();

        var changes = await JsonAsync(family.Device, family.At("changes?since=" + Uri.EscapeDataString(cursor)));

        changes.GetProperty("entries").EnumerateArray().Select(entry => Text(entry, "path")).Should().Equal("new.txt");
    }

    [Fact]
    public async Task EveryReading_OfAShareOfOneFile_TellsNothingOfItsNeighbours()
    {
        using var family = await StartAsync("read");
        var share = await family.Ana.ShareAsync("Team/plan.txt");
        (await family.Ana.GrantAsync(share, "user", family.Bob.UserId, "read")).EnsureSuccessStatusCode();
        string At(string route) => $"/dav-sync/shares/{share}/{route}";
        (await family.Ana.UploadAsync("Team/" + Neighbour)).Dispose();
        var tree = await LinesAsync(family.Device, At("tree"));
        (await family.Ana.DeleteAsync("Team/" + Neighbour)).Dispose();
        using var content = new ByteArrayContent([4, 5]);
        (await family.Ana.Api.SendContentAsync(HttpMethod.Put, "/api/files/content?path=Team/plan.txt&overwrite=true", content, Token)).EnsureSuccessStatusCode();

        var changes = await JsonAsync(family.Device, At("changes?since=" + Uri.EscapeDataString(Text(tree[0], "cursor"))));
        var neighbour = await JsonAsync(family.Device, At("entry?path=" + Neighbour));
        var nothing = await JsonAsync(family.Device, At("entry?path=never-there.txt"));

        tree[1..^1].Select(line => Text(line, "path")).Should().Equal("plan.txt");
        changes.GetProperty("entries").EnumerateArray().Select(entry => (Text(entry, "path"), Text(entry, "kind"))).Should().Equal(("plan.txt", "file"));
        Text(neighbour, "kind").Should().Be(Text(nothing, "kind"));
        Text(await JsonAsync(family.Device, At("space")), "onlyFile").Should().Be("plan.txt");
    }

    [Fact]
    public async Task Changes_WhenTheFolderAroundASharedFileMoved_NameTheFile()
    {
        using var family = await StartAsync("read");
        var share = await family.Ana.ShareAsync("Team/plan.txt");
        (await family.Ana.GrantAsync(share, "user", family.Bob.UserId, "read")).EnsureSuccessStatusCode();
        var cursor = Text((await LinesAsync(family.Device, $"/dav-sync/shares/{share}/tree"))[0], "cursor");
        (await family.Ana.MoveAsync("Team", "Club")).EnsureSuccessStatusCode();

        var changes = await JsonAsync(family.Device, $"/dav-sync/shares/{share}/changes?since={Uri.EscapeDataString(cursor)}");

        changes.GetProperty("entries").EnumerateArray().Select(entry => (Text(entry, "path"), Text(entry, "kind"))).Should().Equal(("plan.txt", "file"));
    }

    [Theory]
    [InlineData("space")]
    [InlineData("tree")]
    [InlineData("changes")]
    [InlineData("entry")]
    [InlineData("events")]
    public async Task EveryReading_OfAShareTakenBack_AnswersNotFound(string route)
    {
        using var family = await StartAsync("write");
        (await family.Ana.Api.DeleteAsync($"/api/shares/{family.Share}", Token)).EnsureSuccessStatusCode();

        using var answer = await family.Device.GetAsync(new Uri(family.At(route), UriKind.Relative), HttpCompletionOption.ResponseHeadersRead, Token);

        answer.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task EveryRoute_WithAPasswordOfOneFolder_KnowsNoShare()
    {
        using var family = await StartAsync("read");
        await family.Bob.CreateFolderAsync("Mine");
        using var limited = await FolderDeviceAsync(family.Factory, family.Bob, "bob", "Mine");

        using var list = await limited.GetAsync(new Uri("/dav-sync/shares", UriKind.Relative), Token);
        using var tree = await limited.GetAsync(new Uri(family.At("tree"), UriKind.Relative), Token);
        using var file = await limited.GetAsync(new Uri($"/dav-shares/{family.Share}/plan.txt", UriKind.Relative), Token);

        new[] { list.StatusCode, tree.StatusCode, file.StatusCode }.Should().AllBeEquivalentTo(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Put_InAShareNamedByItsId_WritesThere()
    {
        using var family = await StartAsync("write");
        using var body = new StringContent("from bob", Encoding.UTF8, "text/plain");
        using var stored = await family.Device.PutAsync(new Uri($"/dav-shares/{family.Share}/sent.txt", UriKind.Relative), body, Token);
        using var move = new HttpRequestMessage(new HttpMethod("MOVE"), new Uri($"/dav-shares/{family.Share}/sent.txt", UriKind.Relative));
        move.Headers.Add("Destination", $"http://localhost/dav-shares/{family.Share}/moved.txt");

        using var moved = await family.Device.SendAsync(move, Token);

        stored.StatusCode.Should().Be(HttpStatusCode.Created);
        moved.StatusCode.Should().Be(HttpStatusCode.Created);
        (await family.Ana.NamesAsync("Team")).Should().Contain("moved.txt").And.NotContain("sent.txt");
    }

    [Fact]
    public async Task EveryRequest_ByTheIdOfAShareNotGiven_AnswersNotFound()
    {
        using var family = await StartAsync("read");
        await family.Ana.CreateFolderAsync("Secret");
        var other = await family.Ana.ShareAsync("Secret");

        using var tree = await family.Device.GetAsync(new Uri($"/dav-sync/shares/{other}/tree", UriKind.Relative), Token);
        using var files = await family.Device.GetAsync(new Uri($"/dav-shares/{other}/x.txt", UriKind.Relative), Token);

        tree.StatusCode.Should().Be(HttpStatusCode.NotFound);
        files.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Stream_OfAShare_SignalsItsChangesAndEndsOnceItIsTakenBack()
    {
        using var family = await StartAsync("read", new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Sync:KeepAliveInterval"] = "00:00:01" });
        using var stream = await OpenAsync(family.Device, family.At("events"));
        await ReadUntilAsync(stream, "event: ping");
        (await family.Ana.UploadAsync("outside.txt")).Dispose();
        var silent = await ReadUntilAsync(stream, "event: ping");
        (await family.Ana.UploadAsync("Team/new.txt")).Dispose();
        var told = await ReadUntilAsync(stream, "event: changed");
        (await family.Ana.Api.DeleteAsync($"/api/shares/{family.Share}", Token)).EnsureSuccessStatusCode();

        await ReadUntilAsync(stream, "never sent");

        silent.Should().NotContain("changed");
        told.Should().Contain("changed");
        (await stream.ReadLineAsync(Token)).Should().BeNull("the stream ended");
    }

    [Fact]
    public async Task Stream_OfAShare_TakesAPlaceOfTheGuestAndNoneOfTheOwner()
    {
        using var family = await StartAsync("read", new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Sync:MaximumStreamsPerAccount"] = "1" });
        using var owner = await DeviceAsync(family.Factory, family.Ana, "ana", "PC");
        using var stream = await OpenAsync(family.Device, family.At("events"));

        using var ofOwner = await owner.GetAsync("/dav-sync/events", HttpCompletionOption.ResponseHeadersRead, Token);
        using var ofGuest = await family.Device.GetAsync("/dav-sync/events", HttpCompletionOption.ResponseHeadersRead, Token);

        ofOwner.StatusCode.Should().Be(HttpStatusCode.OK);
        ofGuest.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    private static async Task<Family> StartAsync(string right, Dictionary<string, string>? settings = null)
    {
        var factory = new TidholdServerFactory(settings: settings);
        var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Team");
        await ana.CreateFolderAsync("Team/Deep");
        (await ana.UploadAsync("Team/plan.txt")).Dispose();
        (await ana.UploadAsync("Team/Deep/a.txt")).Dispose();
        var share = await ana.ShareAsync("Team");
        (await ana.GrantAsync(share, "user", bob.UserId, right)).EnsureSuccessStatusCode();
        return new Family(factory, ana, bob, share, await DeviceAsync(factory, bob, "bob", "PC"));
    }

    private static string Text(JsonElement value, string name) => value.GetProperty(name).GetString() ?? string.Empty;

    private static async Task<JsonElement> JsonAsync(HttpClient client, string address)
    {
        using var response = await client.GetAsync(new Uri(address, UriKind.Relative), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return JsonElement.Parse(await response.Content.ReadAsStringAsync(Token));
    }

    private static async Task<List<JsonElement>> LinesAsync(HttpClient client, string address)
    {
        using var response = await client.GetAsync(new Uri(address, UriKind.Relative), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return [.. (await response.Content.ReadAsStringAsync(Token)).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonElement.Parse(line))];
    }

    private static async Task<StreamReader> OpenAsync(HttpClient client, string address)
    {
        var response = await client.GetAsync(new Uri(address, UriKind.Relative), HttpCompletionOption.ResponseHeadersRead, Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return new StreamReader(await response.Content.ReadAsStreamAsync(Token));
    }

    // Reads whole lines up to the one expected, or to the end of the stream.
    private static async Task<string> ReadUntilAsync(StreamReader stream, string expected)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(Patience);
        var read = new List<string>();
        while (await stream.ReadLineAsync(limit.Token) is { } line)
        {
            read.Add(line);
            if (line.Contains(expected, StringComparison.Ordinal))
            {
                break;
            }
        }

        return string.Join('\n', read);
    }

    /// <summary>ana, who shares a folder, and bob, who reads it from a computer.</summary>
    private sealed record Family(TidholdServerFactory Factory, ShareTestSession Ana, ShareTestSession Bob, Guid Share, HttpClient Device) : IDisposable
    {
        public string At(string route) => $"/dav-sync/shares/{Share}/{route}";

        public void Dispose()
        {
            Device.Dispose();
            Ana.Dispose();
            Bob.Dispose();
            Factory.Dispose();
        }
    }
}
