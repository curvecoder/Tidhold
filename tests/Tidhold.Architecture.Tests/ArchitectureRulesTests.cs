using System.Reflection;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using NetArchTest.Rules;

namespace Tidhold.Architecture.Tests;

public sealed partial class ArchitectureRulesTests
{
    private const string ServerName = "Tidhold.Server";

    // Folder under src/ and assembly name of each production project. The release tool is named for the command line.
    private static readonly (string Folder, string Assembly)[] ProductionProjects =
    [
        (ServerName, ServerName),
        ("Tidhold.Ctl", "tidholdctl"),
        ("Tidhold.Sync", "Tidhold.Sync"),
        ("Tidhold.Sync.Cli", "tidhold-sync"),
        ("Tidhold.Sync.Desktop", "Tidhold.Sync.Desktop"),
    ];

    // The composition root of a console tool hands Console.Out to the rest: the presentation layer of a command line
    // tool (charter Rule 9).
    private static readonly string[] ConsoleEntryPoints =
        [Path.Combine("src", "Tidhold.Ctl", "Program.cs"), Path.Combine("src", "Tidhold.Sync.Cli", "Program.cs")];

    public static TheoryData<string> ProductionAssemblyNames => new(ProductionProjects.Select(project => project.Assembly));

    [Theory]
    [MemberData(nameof(ProductionAssemblyNames))]
    public void Types_WhenAssemblyIsInspected_DoNotUseCatchAllNames(string assemblyName)
    {
        var result = WrittenTypesOf(assemblyName)
            .ShouldNot()
            .HaveNameMatching(".*(Helper|Utils|Manager|Common).*")
            .GetResult();

        result.IsSuccessful.Should().BeTrue($"catch-all type names are forbidden: {FormatFailures(result)}");
    }

    [Theory]
    [MemberData(nameof(ProductionAssemblyNames))]
    public void Types_WhenAssemblyIsInspected_DoNotResideInCatchAllNamespaces(string assemblyName)
    {
        var result = WrittenTypesOf(assemblyName)
            .ShouldNot()
            .ResideInNamespaceMatching(@".*\.(Helper|Helpers|Utils|Manager|Managers|Common)(\..*)?$")
            .GetResult();

        result.IsSuccessful.Should().BeTrue($"catch-all namespaces are forbidden: {FormatFailures(result)}");
    }

    [Theory]
    [MemberData(nameof(ProductionAssemblyNames))]
    public void Types_WhenAssemblyIsInspected_DoNotUseSelfPraisingQualifiers(string assemblyName)
    {
        var result = WrittenTypesOf(assemblyName)
            .ShouldNot()
            .HaveNameMatching(".*(Robust|Resilient|Resiliency|Seamless|Smart|Advanced|Comprehensive|Ultimate).*")
            .GetResult();

        result.IsSuccessful.Should().BeTrue($"vague qualifiers are forbidden in type names: {FormatFailures(result)}");
    }

    [Fact]
    public void ProductionSources_WhenScanned_ContainNoWarningSuppression()
    {
        var violations = FindProductionLines(WarningSuppressionRegex(), "*.cs");

        violations.Should().BeEmpty("pragma warning disable, NOSONAR and SuppressMessage are forbidden");
    }

    [Fact]
    public void ProductionSources_WhenScanned_ContainNoNullForgivingOperator()
    {
        var violations = FindProductionLines(NullForgivingRegex(), "*.cs");

        violations.Should().BeEmpty("the null-forgiving operator is forbidden outside EF Core configuration and tests");
    }

    [Fact]
    public void AllSources_WhenScanned_ContainNoEmptyCatchBlock()
    {
        var violations = FindMultilineMatches(EmptyCatchRegex());

        violations.Should().BeEmpty("a catch block must log, rethrow or document why the exception is tolerated");
    }

    [Fact]
    public void ProductionSources_WhenScanned_DoNotCopyPrimaryConstructorParametersIntoFields()
    {
        var violations = FindProductionLines(PrimaryConstructorFieldCopyRegex(), "*.cs");

        violations.Should().BeEmpty("primary constructor parameters are used directly, not copied into private readonly fields");
    }

    [Fact]
    public void ProductionSources_WhenScanned_DoNotUseConsoleOrAmbientClock()
    {
        var violations = FindProductionLines(InfrastructureCallRegex(), "*.cs")
            .Where(violation => !Array.Exists(ConsoleEntryPoints, entry => violation.StartsWith(entry + ":", StringComparison.Ordinal)) || violation.Contains("DateTime", StringComparison.Ordinal));

        violations.Should().BeEmpty("Console and DateTime.Now must be injected (ILogger, TimeProvider)");
    }

    [Fact]
    public void WebSources_WhenScanned_LoadNoExternalScriptOrStylesheet()
    {
        var webDirectory = Path.Combine(FindSolutionDirectory(), "web");
        var files = EnumerateFiles(webDirectory, "*.html")
            .Concat(EnumerateFiles(Path.Combine(webDirectory, "src"), "*.svelte"));
        var violations = files
            .SelectMany(file => File.ReadAllLines(file)
                .Select((line, index) => (line, index))
                .Where(entry => ExternalAssetRegex().IsMatch(entry.line))
                .Select(entry => $"{Path.GetRelativePath(webDirectory, file)}:{entry.index + 1}: {entry.line.Trim()}"))
            .ToList();

        violations.Should().BeEmpty("the interface ships every asset itself so the content security policy can forbid other origins");
    }

    [Fact]
    public void TestMethods_WhenScanned_FollowThreePartNamingConvention()
    {
        var testsDirectory = Path.Combine(FindSolutionDirectory(), "tests");
        var violations = new List<string>();

        foreach (var file in EnumerateFiles(testsDirectory, "*.cs"))
        {
            var lines = File.ReadAllLines(file);
            var awaitingDeclaration = false;

            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (IsTestAttributeLine(line))
                {
                    awaitingDeclaration = true;
                    continue;
                }

                if (!awaitingDeclaration)
                {
                    continue;
                }

                var match = TestMethodDeclarationRegex().Match(line);
                if (match.Success)
                {
                    awaitingDeclaration = false;
                    var name = match.Groups["name"].Value;
                    if (!IsThreePartName(name))
                    {
                        violations.Add($"{Path.GetRelativePath(testsDirectory, file)}:{i + 1} => {name}");
                    }
                }
                else if (line.Length > 0 && !IsAttributeOrCommentLine(line))
                {
                    awaitingDeclaration = false;
                }
            }
        }

        violations.Should().BeEmpty("tests are named MethodUnderTest_Condition_ExpectedResult");
    }

    // The compiler of the views of Avalonia adds types of its own to the assembly.
    private static PredicateList WrittenTypesOf(string assemblyName) =>
        Types.InAssembly(Assembly.Load(assemblyName)).That().DoNotResideInNamespace("CompiledAvaloniaXaml");

    private static bool IsTestAttributeLine(string line) =>
        line.StartsWith("[Fact", StringComparison.Ordinal)
        || line.StartsWith("[Theory", StringComparison.Ordinal)
        || line.StartsWith("[Avalonia", StringComparison.Ordinal);

    private static bool IsThreePartName(string name)
    {
        var parts = name.Split('_');
        return parts.Length == 3 && parts.All(part => part.Length > 0);
    }

    private static bool IsAttributeOrCommentLine(string line) =>
        line.StartsWith('[') || line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith("/*", StringComparison.Ordinal);

    private static string FormatFailures(NetArchTest.Rules.TestResult result) =>
        string.Join(", ", result.FailingTypeNames ?? []);

    private static List<string> FindProductionLines(Regex regex, string pattern)
    {
        var solutionDirectory = FindSolutionDirectory();
        var violations = new List<string>();

        foreach (var file in ProductionProjects.SelectMany(project => EnumerateFiles(Path.Combine(solutionDirectory, "src", project.Folder), pattern)))
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (regex.IsMatch(lines[i]))
                {
                    violations.Add($"{Path.GetRelativePath(solutionDirectory, file)}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }

        return violations;
    }

    [Fact]
    public void TestSources_WhenScanned_HaveNoAssertionSkippedByANullConditional()
    {
        var violations = FindMultilineMatches(SkippedAssertionRegex());

        violations.Should().BeEmpty("a null-conditional before Should() skips the whole assertion when its left side is null, and the test passes without checking anything");
    }

    private static List<string> FindMultilineMatches(Regex regex)
    {
        var solutionDirectory = FindSolutionDirectory();
        var violations = new List<string>();

        foreach (var file in new[] { "src", "tests", "tools" }.SelectMany(root => EnumerateFiles(Path.Combine(solutionDirectory, root), "*.cs")))
        {
            var content = File.ReadAllText(file);
            violations.AddRange(regex.Matches(content)
                .Select(match => $"{Path.GetRelativePath(solutionDirectory, file)}: {match.Value.Trim()}"));
        }

        return violations;
    }

    private static IEnumerable<string> EnumerateFiles(string directory, string pattern)
    {
        var separator = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(directory, pattern, SearchOption.AllDirectories)
            .Where(file =>
            {
                var relative = Path.GetRelativePath(directory, file);
                return !IsUnder(relative, "bin", separator)
                    && !IsUnder(relative, "obj", separator)
                    && !IsUnder(relative, "node_modules", separator)
                    && !IsUnder(relative, "wwwroot", separator)
                    && !relative.Contains($"{separator}Migrations{separator}", StringComparison.OrdinalIgnoreCase);
            });
    }

    private static bool IsUnder(string relativePath, string folder, char separator) =>
        relativePath.StartsWith($"{folder}{separator}", StringComparison.OrdinalIgnoreCase)
        || relativePath.Contains($"{separator}{folder}{separator}", StringComparison.OrdinalIgnoreCase);

    private static string FindSolutionDirectory() => SolutionDirectory.Path;

    [GeneratedRegex(@"public\s+(?:async\s+)?(?:Task|void|ValueTask)\s+(?<name>[A-Za-z0-9_]+)\s*\(", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex TestMethodDeclarationRegex();

    [GeneratedRegex(@"#pragma\s+warning\s+disable|//\s*NOSONAR|\[\s*SuppressMessage", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex WarningSuppressionRegex();

    // A bang glued to an identifier, closing parenthesis or bracket and followed by a member access, an index
    // or a separator is a null-forgiving operator. Inequality, negation and punctuation inside strings are not.
    [GeneratedRegex(@"[\w)\]]![.;,)\[\]]", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex NullForgivingRegex();

    [GeneratedRegex(@"\?\.(?:[\w.\[\]""]|\(\))*\.Should\(\)", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex SkippedAssertionRegex();

    [GeneratedRegex(@"catch\s*(?:\([^)]*\))?\s*(?:when\s*\([^)]*\)\s*)?\{\s*\}", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex EmptyCatchRegex();

    [GeneratedRegex(@"private readonly [\w.]+(<[^>]+>)?\?? _\w+ = [a-z]\w*;", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex PrimaryConstructorFieldCopyRegex();

    [GeneratedRegex(@"\bConsole\.|\bDateTime(?:Offset)?\.(?:Now|UtcNow)\b", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex InfrastructureCallRegex();

    [GeneratedRegex(@"<(?:script|link)[^>]+(?:src|href)\s*=\s*[""']?(?:https?:)?//", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex ExternalAssetRegex();
}
