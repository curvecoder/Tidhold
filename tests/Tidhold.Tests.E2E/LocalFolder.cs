namespace Tidhold.Tests.E2E;

/// <summary>A folder of the test machine that a test fills and the browser's folder picker sends. Deleted at the end.</summary>
internal sealed class LocalFolder(string prefix = "tidhold-e2e-") : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory(prefix).FullName;

    public void Write(string relativePath, byte[] content)
    {
        var full = System.IO.Path.Combine(Path, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full) ?? Path);
        File.WriteAllBytes(full, content);
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
