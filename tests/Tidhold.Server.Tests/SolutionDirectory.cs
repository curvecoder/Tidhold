using System.Reflection;

namespace Tidhold.Server.Tests;

internal static class SolutionDirectory
{
    public static string Path { get; } =
        typeof(SolutionDirectory).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => string.Equals(attribute.Key, "SolutionDirectory", StringComparison.Ordinal))?.Value
        ?? throw new InvalidOperationException("The SolutionDirectory assembly metadata written by the test project is missing.");
}
