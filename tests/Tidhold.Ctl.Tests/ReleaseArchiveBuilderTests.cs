using System.Formats.Tar;
using System.IO.Compression;
using AwesomeAssertions;
using Tidhold.Packaging;

namespace Tidhold.Ctl.Tests;

/// <summary>The archive the packaging script writes, read back by tidholdctl (ADR 0012).</summary>
public sealed class ReleaseArchiveBuilderTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("tidhold-packaging-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Write_WhenGivenAStagingFolder_StoresItsFilesAtTheRootWithUnixModes()
    {
        var staging = Staging("2.0.0");
        var archive = Path.Combine(directory.FullName, "out", "tidhold-2.0.0-linux-x64.tar.gz");

        await ReleaseArchiveBuilder.WriteAsync(staging, archive, ["server/Tidhold.Server", "bin/tidhold-start"], Token);

        var entries = await ReadAsync(archive);
        entries.Keys.Should().Contain(["release.json", "server/Tidhold.Server", "server/appsettings.json", "bin/tidhold-start"]);
        entries["server/Tidhold.Server"].Should().HaveFlag(UnixFileMode.UserExecute).And.HaveFlag(UnixFileMode.OtherExecute);
        entries["bin/tidhold-start"].Should().HaveFlag(UnixFileMode.UserExecute);
        entries["server/appsettings.json"].Should().NotHaveFlag(UnixFileMode.UserExecute).And.HaveFlag(UnixFileMode.OtherRead);
    }

    [Fact]
    public async Task Write_WhenAnArchiveWasWrittenBefore_ReplacesItsChecksumLineOnly()
    {
        var output = Path.Combine(directory.FullName, "out");
        Directory.CreateDirectory(output);
        await File.WriteAllTextAsync(Path.Combine(output, "SHA256SUMS.txt"), "abc  other.tar.gz\n0000  tidhold-2.0.0-linux-x64.tar.gz\n", Token);
        var archive = Path.Combine(output, "tidhold-2.0.0-linux-x64.tar.gz");

        await ReleaseArchiveBuilder.WriteAsync(Staging("2.0.0"), archive, [], Token);

        var lines = await File.ReadAllLinesAsync(Path.Combine(output, "SHA256SUMS.txt"), Token);
        lines.Should().HaveCount(2).And.Contain("abc  other.tar.gz");
        (await ReleaseChecksum.FindProblemAsync(archive, Token)).Should().BeNull();
    }

    [Fact]
    public async Task RecordChecksum_WhenAFileOfTheReleaseIsNoArchive_AddsItToTheListWithItsChecksum()
    {
        // The packages of Tidhold Sync join the signed list this way.
        var output = Path.Combine(directory.FullName, "out");
        await ReleaseArchiveBuilder.WriteAsync(Staging("2.0.0"), Path.Combine(output, "tidhold-2.0.0-linux-x64.tar.gz"), [], Token);
        var installer = Path.Combine(output, "Setup.exe");
        await File.WriteAllTextAsync(installer, "installer", Token);

        await ReleaseArchiveBuilder.RecordChecksumAsync(installer, Token);

        (await File.ReadAllLinesAsync(Path.Combine(output, "SHA256SUMS.txt"), Token)).Should().HaveCount(2);
        (await ReleaseChecksum.FindProblemAsync(installer, Token)).Should().BeNull();
    }

    [Fact]
    public async Task Write_WhenRunOnAnySystem_EndsChecksumLinesWithLineFeedsOnly()
    {
        // sha256sum -c on Linux reads a carriage return as part of the file name and fails on every line.
        var archive = Path.Combine(directory.FullName, "out", "tidhold-2.0.0-linux-x64.tar.gz");

        await ReleaseArchiveBuilder.WriteAsync(Staging("2.0.0"), archive, [], Token);

        var text = await File.ReadAllTextAsync(Path.Combine(directory.FullName, "out", "SHA256SUMS.txt"), Token);
        text.Should().NotContain("\r").And.EndWith("tidhold-2.0.0-linux-x64.tar.gz\n");
    }

    [Fact]
    public async Task Write_WhenTidholdctlUpdatesFromIt_InstallsTheRelease()
    {
        var archive = Path.Combine(directory.FullName, "out", "tidhold-2.0.0-linux-x64.tar.gz");
        await ReleaseArchiveBuilder.WriteAsync(Staging("2.0.0"), archive, ["server/Tidhold.Server"], Token);
        var privateKey = Path.Combine(directory.FullName, "release-signing.pem");
        var publicKey = Path.Combine(directory.FullName, "release-signing.pub");
        await File.WriteAllTextAsync(privateKey, TestReleaseKey.PrivatePem, Token);
        await File.WriteAllTextAsync(publicKey, TestReleaseKey.PublicPem, Token);
        await ReleaseSigner.SignAsync(Path.Combine(directory.FullName, "out", "SHA256SUMS.txt"), privateKey, publicKey, Token);
        using var fixture = new ControlFixture();

        var updated = await fixture.Deployer.UpdateAsync(archive, Token);

        updated.Should().BeTrue(fixture.Output.ToString());
        File.Exists(Path.Combine(fixture.Layout.ReleasesDirectory, "2.0.0", "server", "appsettings.json")).Should().BeTrue();
    }

    public void Dispose() => directory.Delete(recursive: true);

    private static async Task<Dictionary<string, UnixFileMode>> ReadAsync(string archive)
    {
        var modes = new Dictionary<string, UnixFileMode>(StringComparer.Ordinal);
        var file = File.OpenRead(archive);
        await using (file.ConfigureAwait(false))
        {
            var gzip = new GZipStream(file, CompressionMode.Decompress);
            await using (gzip.ConfigureAwait(false))
            {
                var reader = new TarReader(gzip);
                await using (reader.ConfigureAwait(false))
                {
                    while (await reader.GetNextEntryAsync(cancellationToken: Token) is { } entry)
                    {
                        modes[entry.Name] = entry.Mode;
                    }
                }
            }
        }

        return modes;
    }

    private string Staging(string version)
    {
        var staging = Directory.CreateDirectory(Path.Combine(directory.FullName, "staging")).FullName;
        Directory.CreateDirectory(Path.Combine(staging, "server"));
        Directory.CreateDirectory(Path.Combine(staging, "bin"));
        File.WriteAllText(Path.Combine(staging, "release.json"), $$"""{"version":"{{version}}"}""");
        File.WriteAllText(Path.Combine(staging, "server", "Tidhold.Server"), "binary");
        File.WriteAllText(Path.Combine(staging, "server", "appsettings.json"), "{}");
        File.WriteAllText(Path.Combine(staging, "bin", "tidhold-start"), "#!/bin/sh");
        return staging;
    }
}
