using Microsoft.Win32.SafeHandles;

namespace Tidhold.Server.Hosting;

/// <summary>
/// The check of request files on systems other than Linux, where the server only runs for development and tests: it refuses a
/// link, and cannot read who owns the file.
/// </summary>
internal sealed class PortableRequestFileAuthorCheck : IRequestFileAuthorCheck
{
    public string? Refusal(string path, SafeFileHandle file) =>
        new FileInfo(path).LinkTarget is null ? null : "it is a link. Links are never followed.";
}
