using System.Reflection;

namespace Tidhold.Architecture.Tests;

/// <summary>Root of the repository, written by the test project because build outputs live outside it (charter 1.1).</summary>
internal static class SolutionDirectory
{
    public static string Path { get; } =
        typeof(SolutionDirectory).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => string.Equals(attribute.Key, "SolutionDirectory", StringComparison.Ordinal))?.Value
        ?? throw new InvalidOperationException("The SolutionDirectory assembly metadata written by the test project is missing.");
}
