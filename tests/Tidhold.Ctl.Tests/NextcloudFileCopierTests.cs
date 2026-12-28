using AwesomeAssertions;
using Microsoft.Extensions.Options;
using Tidhold.Ctl.Nextcloud;

namespace Tidhold.Ctl.Tests;

/// <summary>
/// The part of <c>tidholdctl import-nextcloud</c> that runs as the service account: the report of the server and the copy of
/// the files into the home of the account (ADR 0052).
/// </summary>
public sealed class NextcloudFileCopierTests : IDisposable
{
    private const string Token = "dG9rZW4tb2YtdGhlLWludml0YXRpb24";
    private static readonly DateTimeOffset Modified = new(2024, 5, 17, 8, 30, 0, TimeSpan.Zero);

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("tidholdctl-nextcloud-files-");
    private readonly StringWriter output = new();
    private readonly FakeNextcloud nextcloud = new();

    private string RequestFile => Path.Combine(directory.FullName, "import-nextcloud");

    private string Home => Path.Combine(directory.FullName, "homes", "ana");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CopyAsync_WhenTheAccountWasCreated_PrintsItsLinkAndCopiesTheFilesWithTheirDates()
    {
        await WriteResultAsync(created: true);
        nextcloud.AddFile("Photos/2024/plage.jpg", "jpeg", Modified);
        nextcloud.AddFile("notes.txt", "hello", Modified.AddDays(1));

        var copied = await Copier().CopyAsync(Server(), Token, Cancellation);

        copied.Should().BeTrue(output.ToString());
        output.ToString().Should().Contain($"https://tidhold.example.org/#/link/{Token}").And.Contain("2 files copied");
        (await File.ReadAllTextAsync(Path.Combine(Home, "Photos", "2024", "plage.jpg"), Cancellation)).Should().Be("jpeg");
        File.GetLastWriteTimeUtc(Path.Combine(Home, "notes.txt")).Should().Be(Modified.AddDays(1).UtcDateTime);
        File.Exists(RequestFile + ".result").Should().BeFalse();
    }

    [Fact]
    public async Task CopyAsync_WhenTheConnectionIsLostDuringAFile_ReportsItAndCopiesTheOthers()
    {
        await WriteResultAsync(created: false);
        nextcloud.AddFile("a-film.mp4", "film", Modified);
        nextcloud.AddFile("notes.txt", "hello", Modified);
        nextcloud.BrokenDownloads.Add("a-film.mp4");

        var copied = await Copier().CopyAsync(Server(), Token, Cancellation);

        copied.Should().BeFalse();
        output.ToString().Should().Contain("a-film.mp4");
        File.Exists(Path.Combine(Home, "notes.txt")).Should().BeTrue();
        Directory.GetFiles(Home).Should().ContainSingle("no half file is left");
    }

    [Fact]
    public async Task CopyAsync_WhenTheAccountExisted_PrintsNoLink()
    {
        await WriteResultAsync(created: false);

        await Copier().CopyAsync(Server(), Token, Cancellation);

        output.ToString().Should().NotContain("#/link/");
    }

    [Fact]
    public async Task CopyAsync_WhenTheServerImportedCollections_PrintsWhatItImported()
    {
        await WriteResultAsync(created: false, "collection=calendar\tFamily\t12\t0\t3\t1\t", "collection=address-book\tFriends\t0\t0\t0\t0\tFileTooLarge");

        await Copier().CopyAsync(Server(), Token, Cancellation);

        output.ToString().Should().Contain("Family").And.Contain("12 imported").And.Contain("1 refused")
            .And.Contain("Friends").And.Contain("FileTooLarge");
    }

    [Fact]
    public async Task CopyAsync_WhenRunAgain_CopiesNothingTwice()
    {
        nextcloud.AddFile("notes.txt", "hello", Modified);
        await WriteResultAsync(created: false);
        await Copier().CopyAsync(Server(), Token, Cancellation);
        await WriteResultAsync(created: false);
        nextcloud.Requests.Clear();

        await Copier().CopyAsync(Server(), Token, Cancellation);

        nextcloud.Requests.Should().NotContain(request => request.StartsWith("GET /remote.php/dav/files/", StringComparison.Ordinal));
        output.ToString().Should().Contain("1 already there");
    }

    [Fact]
    public async Task CopyAsync_WhenAFileOfTheSameNameDiffers_KeepsTheOneInTidholdAndListsIt()
    {
        nextcloud.AddFile("notes.txt", "from nextcloud", Modified);
        Directory.CreateDirectory(Home);
        await File.WriteAllTextAsync(Path.Combine(Home, "notes.txt"), "written in tidhold", Cancellation);
        await WriteResultAsync(created: false);

        await Copier().CopyAsync(Server(), Token, Cancellation);

        (await File.ReadAllTextAsync(Path.Combine(Home, "notes.txt"), Cancellation)).Should().Be("written in tidhold");
        output.ToString().Should().Contain("notes.txt").And.Contain("kept");
    }

    [Fact]
    public async Task CopyAsync_WhenANameIsRefusedOrAnEntryIsShared_SkipsAndListsIt()
    {
        nextcloud.AddFile("Plans: 2025.txt", "x", Modified);
        nextcloud.AddFile("con.txt", "x", Modified);
        nextcloud.AddFile("from-ben.pdf", "x", Modified, permissions: "SRGDNVW");
        nextcloud.AddFile("kept.txt", "x", Modified);
        await WriteResultAsync(created: false);

        await Copier().CopyAsync(Server(), Token, Cancellation);

        Directory.GetFiles(Home).Select(Path.GetFileName).Should().Equal("kept.txt");
        output.ToString().Should().Contain("Plans: 2025.txt").And.Contain("con.txt").And.Contain("from-ben.pdf");
    }

    [Fact]
    public async Task CopyAsync_WhenTheHomeHoldsALinkInPlaceOfAFolder_DoesNotWriteThroughIt()
    {
        nextcloud.AddFile("Docs/a.txt", "x", Modified);
        var outside = Path.Combine(directory.FullName, "outside");
        Directory.CreateDirectory(Home);
        FolderLink.Create(Path.Combine(Home, "Docs"), outside);
        await WriteResultAsync(created: false);

        await Copier().CopyAsync(Server(), Token, Cancellation);

        Directory.GetFileSystemEntries(outside).Should().BeEmpty();
        output.ToString().Should().Contain("Docs").And.Contain("link");
    }

    [Fact]
    public async Task CopyAsync_WhenTheServerLeftNoResult_SaysItDidNotApplyTheRequest()
    {
        var copied = await Copier().CopyAsync(Server(), Token, Cancellation);

        copied.Should().BeFalse();
        output.ToString().Should().Contain("journalctl");
    }

    [Fact]
    public async Task CopyAsync_WhenTheQuotaLeavesRoomForSomeFiles_CopiesThoseAndSkipsTheRest()
    {
        await WriteResultAsync(created: false, "space-left=8");
        nextcloud.AddFile("a.txt", "12345", Modified);
        nextcloud.AddFile("b.txt", "67890", Modified);

        await Copier().CopyAsync(Server(), Token, Cancellation);

        Directory.GetFiles(Home).Should().HaveCount(1);
        output.ToString().Should().Contain("quota").And.Contain("1 files copied");
    }

    [Fact]
    public async Task CopyAsync_WhenNextcloudSendsMoreThanItAnnounced_KeepsNothingOfTheFile()
    {
        await WriteResultAsync(created: false);
        nextcloud.AddFile("big.bin", new string('x', 100), Modified);
        nextcloud.AnnouncedLengths["big.bin"] = 3;

        await Copier().CopyAsync(Server(), Token, Cancellation);

        Directory.GetFiles(Home).Should().BeEmpty();
        output.ToString().Should().Contain("big.bin").And.Contain("1 failed");
    }

    [Fact]
    public async Task CopyAsync_WhenFoldersGoDeeperThanAllowed_SkipsWhatLiesBelow()
    {
        await WriteResultAsync(created: false);
        nextcloud.AddFile("a/b/c/deep.txt", "deep", Modified);
        nextcloud.AddFile("a/shallow.txt", "shallow", Modified);

        await Copier(maximumFolderDepth: 2).CopyAsync(Server(), Token, Cancellation);

        File.Exists(Path.Combine(Home, "a", "shallow.txt")).Should().BeTrue();
        File.Exists(Path.Combine(Home, "a", "b", "c", "deep.txt")).Should().BeFalse();
        output.ToString().Should().Contain("a/b/c").And.Contain("Tidhold:Migration:MaximumFolderDepth");
    }

    public void Dispose()
    {
        output.Dispose();
        nextcloud.Dispose();

        // A recursive delete on Windows fails on a junction: links are removed first, without touching what they point to.
        foreach (var link in directory.EnumerateDirectories("*", SearchOption.AllDirectories).Where(folder => folder.LinkTarget is not null).ToList())
        {
            link.Delete();
        }

        directory.Delete(recursive: true);
    }

    private Task WriteResultAsync(bool created, params string[] collections)
    {
        var lines = new List<string> { $"account={(created ? "created" : "existing")}", $"home={Home}" };
        if (created)
        {
            lines.Add("link-expires-at=2026-12-30T09:00:00.0000000+00:00");
        }

        lines.AddRange(collections);
        Directory.CreateDirectory(Home);
        return File.WriteAllLinesAsync(RequestFile + ".result", lines, Cancellation);
    }

    private NextcloudFileCopier Copier(int maximumFolderDepth = 64)
    {
        var options = Options.Create(new MigrationOptions { NextcloudImportRequestFile = RequestFile, MaximumFolderDepth = maximumFolderDepth });
        var releases = Options.Create(new ReleasesOptions { PublicAddress = "https://tidhold.example.org/" });
        return new NextcloudFileCopier(options, releases, output, new NextcloudClientFactory(options, nextcloud));
    }

    private static NextcloudServer Server() => new(new Uri("https://cloud.example.org/"), "ana", FakeNextcloud.Password);
}
