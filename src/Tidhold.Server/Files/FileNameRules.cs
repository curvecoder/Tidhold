namespace Tidhold.Server.Files;

/// <summary>What a file or folder name may contain on this server.</summary>
/// <param name="PortableNames">Refuse the names Windows refuses, wherever the server runs.</param>
/// <param name="MaximumPathLength">Longest path, in characters.</param>
/// <param name="IsWindows">Whether the server runs on Windows, where a colon opens an alternate data stream.</param>
internal sealed record FileNameRules(bool PortableNames, int MaximumPathLength, bool IsWindows);
