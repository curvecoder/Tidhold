using AwesomeAssertions;
using Tidhold.SecurityScan.Seeding;

namespace Tidhold.SecurityScan.Tests;

public sealed class ScanSessionTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("tidhold-scan-session-");

    [Fact]
    public async Task ReadAsync_WhenTheSessionWasWritten_ReturnsItWithTheAccountPassword()
    {
        var written = new ScanSession("a=b", "X-XSRF-TOKEN", "token", "/s/link", "{}", "Scan-password-7Q");
        await written.WriteAsync(_folder.FullName, TestContext.Current.CancellationToken);

        var read = await ScanSession.ReadAsync(Path.Combine(_folder.FullName, ScanSession.SessionFile), TestContext.Current.CancellationToken);

        read.Should().Be(written with { ApiDocument = string.Empty });
    }

    public void Dispose() => _folder.Delete(recursive: true);
}
