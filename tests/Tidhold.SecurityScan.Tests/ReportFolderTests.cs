using AwesomeAssertions;
using Tidhold.SecurityScan.Evaluation;

namespace Tidhold.SecurityScan.Tests;

public sealed class ReportFolderTests : IDisposable
{
    private const string Nuclei = "nuclei.jsonl";

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("tidhold-reports-");

    public void Dispose() => _folder.Delete(recursive: true);

    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    public async Task Read_WhenNucleiWroteNothing_CountsItsReportAsMissing(string report)
    {
        await File.WriteAllTextAsync(Path.Combine(_folder.FullName, Nuclei), report, TestContext.Current.CancellationToken);

        var (_, read, missing) = await ReportFolder.ReadAsync(_folder.FullName, TestContext.Current.CancellationToken);

        missing.Should().Contain(Nuclei, "it always notes something about the test instance, such as its certificate");
        read.Should().NotContain(Nuclei);
    }
}
