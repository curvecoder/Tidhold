namespace Tidhold.SecurityScan;

/// <summary>
/// Entry point called by scripts/Test-Security.ps1 (ADR 0014). Not top-level statements: their class is named Program, like
/// the server's, which the tests host next to this tool.
/// </summary>
internal static class SecurityScanEntryPoint
{
    public static Task<int> Main(string[] args) => ScanCommandLine.RunAsync(args, Console.Out, Console.Error, CancellationToken.None);
}
