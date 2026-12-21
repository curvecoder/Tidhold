using System.Net;
using System.Text;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>Moves and deletes the file system refuses, links on the way, and requests that skip the anti-forgery token.</summary>
public sealed class FileOrganizationFailureTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Delete_WhenAFileInsideIsHeldOpen_AnswersAProblemAndLeavesTheFolderWhole()
    {
        using var factory = new TidholdServerFactory();
        var (ana, home) = await SignInAsync(factory, "ana");
        using var _ = ana;
        await UploadAsync(ana, "Busy/a.txt", createFolder: "Busy");
        using (var share = await ana.PostAsync("/api/shares", new { path = "Busy" }, Token))
        {
            share.EnsureSuccessStatusCode();
        }

        HttpStatusCode status;
        string body;
        await using (new FileStream(Path.Combine(home, "Busy", "a.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            using var response = await ana.DeleteAsync("/api/files?path=Busy", Token);
            status = response.StatusCode;
            body = await response.Content.ReadAsStringAsync(Token);
        }

        // Linux lets a folder holding an open file be renamed to the trash. Windows refuses, and that refusal is what this test is about.
        // The move to the trash is one rename, so a refusal leaves the folder as it was and no trash entry behind (ADR 0019).
        if (OperatingSystem.IsWindows())
        {
            status.Should().Be(HttpStatusCode.Conflict);
            body.Should().Contain("Nothing was deleted");
            File.Exists(Path.Combine(home, "Busy", "a.txt")).Should().BeTrue();
            using var trash = await ana.Client.GetAsync(new Uri("/api/trash", UriKind.Relative), Token);
            (await trash.Content.ReadAsStringAsync(Token)).Should().Contain("\"items\":[]");
            using var shares = await ana.Client.GetAsync(new Uri("/api/shares", UriKind.Relative), Token);
            (await shares.Content.ReadAsStringAsync(Token)).Should().Contain("\"path\":\"Busy\"");
        }
        else
        {
            status.Should().Be(HttpStatusCode.NoContent);
        }
    }

    [Fact]
    public async Task Move_WhenTheSourceIsHeldOpen_AnswersAProblemInsteadOfAnError()
    {
        using var factory = new TidholdServerFactory();
        var (ana, home) = await SignInAsync(factory, "ana");
        using var _ = ana;
        await UploadAsync(ana, "Busy/a.txt", createFolder: "Busy");

        HttpStatusCode status;
        await using (new FileStream(Path.Combine(home, "Busy", "a.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            using var response = await ana.PostAsync("/api/files/move", new { from = "Busy", to = "Moved" }, Token);
            status = response.StatusCode;
        }

        status.Should().Be(OperatingSystem.IsWindows() ? HttpStatusCode.Conflict : HttpStatusCode.OK);
    }

    [Fact]
    public async Task Move_WhenAFolderGoesIntoItselfWithAnotherCase_Answers409OnWindows()
    {
        using var factory = new TidholdServerFactory();
        var (ana, _) = await SignInAsync(factory, "ana");
        using var session = ana;
        await CreateFolderAsync(ana, "photos");

        using var response = await ana.PostAsync("/api/files/move", new { from = "photos", to = "PHOTOS/inner" }, Token);

        // Windows sees "PHOTOS" as the folder itself. Linux sees a folder that does not exist.
        response.StatusCode.Should().Be(OperatingSystem.IsWindows() ? HttpStatusCode.Conflict : HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("move")]
    public async Task Organize_WhenALinkIsOnThePath_Answers403AndLeavesTheTargetAlone(string action)
    {
        using var factory = new TidholdServerFactory();
        var (ana, home) = await SignInAsync(factory, "ana");
        using var _ = ana;
        var outside = Directory.CreateTempSubdirectory("tidhold-outside-").FullName;
        await File.WriteAllTextAsync(Path.Combine(outside, "keep.txt"), "keep", Token);
        var link = Path.Combine(home, "escape");
        await DirectoryLink.CreateAsync(link, outside, Token);
        try
        {
            using var response = string.Equals(action, "delete", StringComparison.Ordinal)
                ? await ana.DeleteAsync("/api/files?path=escape%2Fkeep.txt", Token)
                : await ana.PostAsync("/api/files/move", new { from = "escape/keep.txt", to = "stolen.txt" }, Token);

            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            File.Exists(Path.Combine(outside, "keep.txt")).Should().BeTrue();
        }
        finally
        {
            Directory.Delete(link);
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public async Task Move_WhenAnotherUserNamesTheSamePath_LeavesTheFirstUsersFile()
    {
        using var factory = new TidholdServerFactory();
        var (ana, _) = await SignInAsync(factory, "ana");
        var (bob, _) = await SignInAsync(factory, "bob");
        using var anaSession = ana;
        using var bobSession = bob;
        await UploadAsync(ana, "a.txt");

        using var response = await bob.PostAsync("/api/files/move", new { from = "a.txt", to = "b.txt" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await NamesAsync(ana)).Should().Equal("a.txt");
    }

    [Fact]
    public async Task Organize_WhenTheAntiforgeryTokenIsMissing_Answers400AndChangesNothing()
    {
        using var factory = new TidholdServerFactory();
        var (ana, _) = await SignInAsync(factory, "ana");
        using var _ = ana;
        await UploadAsync(ana, "a.txt");

        using var move = await ana.PostWithoutTokenAsync("/api/files/move", new { from = "a.txt", to = "b.txt" }, Token);
        using var delete = await ana.Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, new Uri("/api/files?path=a.txt", UriKind.Relative)), Token);

        move.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        delete.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await NamesAsync(ana)).Should().Equal("a.txt");
    }

    [Fact]
    public async Task List_WhenANameIsNotInItsComposedForm_LeavesItOut()
    {
        using var factory = new TidholdServerFactory();
        var (ana, home) = await SignInAsync(factory, "ana");
        using var _ = ana;
        await UploadAsync(ana, "é.txt".Normalize(NormalizationForm.FormC));
        await File.WriteAllTextAsync(Path.Combine(home, "é.txt".Normalize(NormalizationForm.FormD)), "decomposed", Token);

        var names = await NamesAsync(ana);

        names.Should().Equal("é.txt".Normalize(NormalizationForm.FormC));
    }

    private static async Task<(ApiSession Session, string Home)> SignInAsync(TidholdServerFactory factory, string userName)
    {
        var userId = await factory.CreateUserAsync(userName);
        var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(userName, AccountSeeder.Password, Token)).Dispose();
        (await NamesAsync(session)).Should().BeEmpty();
        return (session, Path.Combine(factory.DataDirectory, "files", "homes", userId.ToString("N")));
    }

    private static async Task UploadAsync(ApiSession session, string path, string? createFolder = null)
    {
        if (createFolder is not null)
        {
            await CreateFolderAsync(session, createFolder);
        }

        using var response = await session.SendContentAsync(HttpMethod.Put, $"/api/files/content?path={Uri.EscapeDataString(path)}", new ByteArrayContent([1]), Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    private static async Task CreateFolderAsync(ApiSession session, string path)
    {
        using var response = await session.PostAsync("/api/files/folders", new { path }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    private static async Task<string?[]> NamesAsync(ApiSession session)
    {
        using var response = await session.Client.GetAsync(new Uri("/api/files/list?path=", UriKind.Relative), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var listing = await response.ReadJsonAsync(Token);
        return [.. listing.GetProperty("entries").EnumerateArray().Select(entry => entry.GetProperty("name").GetString())];
    }
}
