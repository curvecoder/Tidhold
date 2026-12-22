using Microsoft.Win32.SafeHandles;

namespace Tidhold.Server.Hosting;

/// <summary>
/// Tells whether a request file that tidholdctl leaves for the server's start was written by root (ADR 0040). The data folder
/// belongs to the server's account, so a flaw that lets someone write files as that account must not let them plant a request.
/// </summary>
internal interface IRequestFileAuthorCheck
{
    /// <summary>Why the file at <paramref name="path"/>, opened as <paramref name="file"/>, cannot be trusted, or null when it can.</summary>
    string? Refusal(string path, SafeFileHandle file);
}
