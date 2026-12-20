using System.Net;
using System.Text.Json;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

public sealed class FileOrganizationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreateFolder_WhenTheFolderExistsAndMayBeKept_AnswersOkAndKeepsItsContent()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        await CreateFolderAsync(ana, "Photos");
        await UploadAsync(ana, "Photos/beach.jpg");

        using var response = await ana.PostAsync("/api/files/folders", new { path = "Photos", keepExisting = true }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK, "a folder upload completes a folder that exists already");
        (await NamesAsync(ana, "Photos")).Should().Equal("beach.jpg");
    }

    [Fact]
    public async Task CreateFolder_WhenAFileHasTheNameEvenIfFoldersMayBeKept_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        await UploadAsync(ana, "Photos");

        using var response = await ana.PostAsync("/api/files/folders", new { path = "Photos", keepExisting = true }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CreateFolder_WhenTheFolderExistsWithoutKeeping_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        await CreateFolderAsync(ana, "Photos");

        using var response = await ana.PostAsync("/api/files/folders", new { path = "Photos" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Move_WhenTheTargetNameIsFree_RenamesTheFile()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        await UploadAsync(ana, "draft.txt");

        using var response = await ana.PostAsync("/api/files/move", new { from = "draft.txt", to = "final.txt" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await NamesAsync(ana, string.Empty)).Should().Equal("final.txt");
    }

    [Fact]
    public async Task Move_WhenTheTargetIsInAnotherFolder_MovesTheFolderWithItsContent()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        await CreateFolderAsync(ana, "Holidays");
        await UploadAsync(ana, "Holidays/beach.jpg");
        await CreateFolderAsync(ana, "Archive");

        using var response = await ana.PostAsync("/api/files/move", new { from = "Holidays", to = "Archive/Holidays 2026" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await NamesAsync(ana, "Archive/Holidays 2026")).Should().Equal("beach.jpg");
        (await NamesAsync(ana, string.Empty)).Should().Equal("Archive");
    }

    [Fact]
    public async Task Move_WhenTheTargetExists_Answers409AndChangesNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        await UploadAsync(ana, "a.txt");
        await UploadAsync(ana, "b.txt");

        using var response = await ana.PostAsync("/api/files/move", new { from = "a.txt", to = "b.txt" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await NamesAsync(ana, string.Empty)).Should().Equal("a.txt", "b.txt");
    }

    [Fact]
    public async Task Move_WhenAFolderGoesIntoItself_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        await CreateFolderAsync(ana, "Photos");

        using var response = await ana.PostAsync("/api/files/move", new { from = "Photos", to = "Photos/Inside" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Move_WhenOnlyTheCaseChanges_RenamesTheFile()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        await UploadAsync(ana, "report.txt");

        using var response = await ana.PostAsync("/api/files/move", new { from = "report.txt", to = "Report.txt" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await NamesAsync(ana, string.Empty)).Should().Equal("Report.txt");
    }

    [Theory]
    [InlineData("missing.txt", "other.txt", HttpStatusCode.NotFound)]
    [InlineData("a.txt", "Missing/a.txt", HttpStatusCode.NotFound)]
    [InlineData("", "home", HttpStatusCode.Conflict)]
    [InlineData("a.txt", "", HttpStatusCode.Conflict)]
    [InlineData("a.txt", "../a.txt", HttpStatusCode.BadRequest)]
    public async Task Move_WhenTheRequestCannotBeDone_AnswersWithItsReason(string from, string to, HttpStatusCode expected)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        await UploadAsync(ana, "a.txt");

        using var response = await ana.PostAsync("/api/files/move", new { from, to }, Token);

        response.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task Delete_WhenThePathIsAFolder_RemovesItWithItsContent()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        await CreateFolderAsync(ana, "Old");
        await UploadAsync(ana, "Old/a.txt");
        await UploadAsync(ana, "keep.txt");

        using var response = await ana.DeleteAsync("/api/files?path=Old", Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await NamesAsync(ana, string.Empty)).Should().Equal("keep.txt");
    }

    [Fact]
    public async Task Delete_WhenThePathIsTheHome_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");

        using var response = await ana.DeleteAsync("/api/files?path=", Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Delete_WhenTheFileIsMissing_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");

        using var response = await ana.DeleteAsync("/api/files?path=missing.txt", Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_WhenAnotherUserNamesTheSamePath_LeavesTheFirstUsersFile()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await SignInAsync(factory, "ana");
        using var bob = await SignInAsync(factory, "bob");
        await UploadAsync(ana, "a.txt");

        using var response = await bob.DeleteAsync("/api/files?path=a.txt", Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await NamesAsync(ana, string.Empty)).Should().Equal("a.txt");
    }

    [Fact]
    public async Task List_WhenTheFolderHoldsMoreEntriesThanTheLimit_ReturnsTheFirstOnesAndSaysSo()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Files:MaximumListingEntries"] = "2" });
        using var ana = await SignInAsync(factory, "ana");
        await UploadAsync(ana, "c.txt");
        await UploadAsync(ana, "a.txt");
        await UploadAsync(ana, "b.txt");

        var listing = await ListAsync(ana, string.Empty);

        listing.GetProperty("entries").EnumerateArray().Select(entry => entry.GetProperty("name").GetString()).Should().Equal("a.txt", "b.txt");
        listing.GetProperty("truncated").GetBoolean().Should().BeTrue();
    }

    private static async Task<ApiSession> SignInAsync(TidholdServerFactory factory, string userName)
    {
        await factory.CreateUserAsync(userName);
        var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(userName, AccountSeeder.Password, Token)).Dispose();
        return session;
    }

    private static async Task UploadAsync(ApiSession session, string path)
    {
        using var response = await session.SendContentAsync(HttpMethod.Put, $"/api/files/content?path={Uri.EscapeDataString(path)}", new ByteArrayContent([1]), Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    private static async Task CreateFolderAsync(ApiSession session, string path)
    {
        using var response = await session.PostAsync("/api/files/folders", new { path }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    private static async Task<JsonElement> ListAsync(ApiSession session, string path)
    {
        using var response = await session.Client.GetAsync(new Uri($"/api/files/list?path={Uri.EscapeDataString(path)}", UriKind.Relative), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.ReadJsonAsync(Token);
    }

    private static async Task<string?[]> NamesAsync(ApiSession session, string path) =>
        [.. (await ListAsync(session, path)).GetProperty("entries").EnumerateArray().Select(entry => entry.GetProperty("name").GetString())];
}
