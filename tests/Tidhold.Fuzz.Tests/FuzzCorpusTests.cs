using System.Reflection;
using AwesomeAssertions;

namespace Tidhold.Fuzz.Tests;

/// <summary>
/// Replays the seeds of each fuzz target and every input that once made a parser fail (ADR 0053), so a fixed failure stays
/// fixed in every build, without AFL++.
/// </summary>
public sealed class FuzzCorpusTests
{
    private static readonly string Root =
        typeof(FuzzCorpusTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => string.Equals(attribute.Key, "SolutionDirectory", StringComparison.Ordinal))?.Value
        ?? throw new InvalidOperationException("The SolutionDirectory assembly metadata written by the test project is missing.");

    public static TheoryData<string> Targets => [.. FuzzTargets.Names];

    public static TheoryData<string, string> Inputs
    {
        get
        {
            var inputs = new TheoryData<string, string>();
            foreach (var target in FuzzTargets.Names)
            {
                foreach (var folder in new[] { "corpus", "findings" })
                {
                    var directory = Path.Combine(Root, "fuzz", folder, target);
                    if (!Directory.Exists(directory))
                    {
                        continue;
                    }

                    foreach (var file in Directory.EnumerateFiles(directory).Order(StringComparer.Ordinal))
                    {
                        inputs.Add(target, Path.GetRelativePath(Root, file).Replace('\\', '/'));
                    }
                }
            }

            return inputs;
        }
    }

    [Theory]
    [MemberData(nameof(Targets))]
    public void Corpus_ForEachTarget_HoldsSeeds(string target)
    {
        var directory = Path.Combine(Root, "fuzz", "corpus", target);

        Directory.Exists(directory).Should().BeTrue($"AFL++ starts {target} from the seeds in fuzz/corpus/{target}");
        Directory.EnumerateFiles(directory).Should().NotBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Inputs))]
    public async Task RunAsync_WhenGivenAKnownInput_ReturnsWithoutException(string target, string file)
    {
        var input = await File.ReadAllBytesAsync(Path.Combine(Root, file), TestContext.Current.CancellationToken);

        var run = () => FuzzTargets.RunAsync(target, input);

        await run.Should().NotThrowAsync();
    }
}
