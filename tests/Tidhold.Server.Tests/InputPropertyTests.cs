using System.Text;
using AwesomeAssertions;
using Tidhold.Server.Accounts;
using Tidhold.Server.Blocking;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

/// <summary>
/// Properties of the parsers that read what a client sends, checked on many generated inputs (T13). The generator favours
/// the characters that break paths: separators, dots, look-alikes, control and direction characters, broken surrogates.
/// Each seed gives the same inputs on every run, so a failure can be replayed.
/// </summary>
public sealed class InputPropertyTests
{
    private const int Cases = 20_000;

    private static readonly string[] Pieces =
    [
        "/", "\\", ".", "..", "...", ":", " ", "a", "b", "é", "e\u0301", "\u0000", "\u001F", "\u007F", "\u202E", "\u2066",
        "\uD800", "\uDC00", "\uD83D\uDE00", "\u2024", "\uFE52", "\uFF0E", "\uFF0F", "\u2215", "\u29F5", "%2e", "%2f", "~",
        "CON", "nul", "COM1", "lpt\u00B9", "<", ">", "|", "?", "*", "\"", "\t", "\n", "\u00A0", "\u200B", "\uFEFF", "x\u0338",
    ];

    public static TheoryData<int> Seeds => new(1, 2, 3);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Parse_WhenGivenAnyText_NeverLeavesTheFolderItIsResolvedIn(int seed)
    {
        var random = new Random(seed);
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "tidhold-root"));

        // Resolved by this machine's file system, so only with the rules of the system it runs.
        foreach (var rules in AllRules().Where(rules => rules.IsWindows == OperatingSystem.IsWindows()))
        {
            for (var index = 0; index < Cases; index++)
            {
                var text = Text(random);
                var (path, error) = RelativePath.Parse(text, rules);
                if (path is null)
                {
                    error.Should().NotBeNullOrEmpty();
                    continue;
                }

                var full = Path.GetFullPath(Path.Combine(root, path.Value));
                (string.Equals(full, root, StringComparison.Ordinal) || full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    .Should().BeTrue($"\"{Escape(text)}\" resolved to {full}, outside {root}");
                path.Segments.Where(IsUnsafeSegment).Should().BeEmpty(Escape(text));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Parse_WhenGivenTheValueOfAPathItRead_ReadsTheSamePath(int seed)
    {
        var random = new Random(seed);
        foreach (var rules in AllRules())
        {
            for (var index = 0; index < Cases; index++)
            {
                var (path, _) = RelativePath.Parse(Text(random), rules);
                if (path is null)
                {
                    continue;
                }

                RelativePath.Parse(path.Value, rules).Path.Should().Be(path);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Append_WhenGivenAnyName_AddsOneNameOrRefusesIt(int seed)
    {
        var random = new Random(seed);
        var folder = RelativePath.Parse("photos", new FileNameRules(PortableNames: false, 4096, IsWindows: false)).Path ?? RelativePath.Root;
        foreach (var rules in AllRules())
        {
            for (var index = 0; index < Cases; index++)
            {
                var name = Text(random);
                var (path, _) = folder.Append(name, rules);
                if (path is null)
                {
                    continue;
                }

                path.Segments.Should().HaveCount(2, Escape(name));
                path.Parent.Should().Be(folder);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void PasskeyIdsParse_WhenGivenAnyText_ReturnsBytesOrNullWithoutThrowing(int seed)
    {
        var random = new Random(seed);
        for (var index = 0; index < Cases; index++)
        {
            var bytes = new byte[random.Next(0, 80)];
            random.NextBytes(bytes);

            PasskeyIds.Parse(PasskeyIds.Format(bytes)).Should().Equal(bytes);
            var parse = () => PasskeyIds.Parse(Text(random));
            parse.Should().NotThrow();
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void BlockedRangeParse_WhenGivenAnyText_ReturnsANetworkOrNullWithoutThrowing(int seed)
    {
        var random = new Random(seed);
        string[] network = ["1", "0", "9", ".", ":", "/", "::", "ffff", "255", "32", "128", "96", " ", "-", "a"];
        for (var index = 0; index < Cases; index++)
        {
            var builder = new StringBuilder();
            for (var count = random.Next(1, 16); count > 0; count--)
            {
                builder.Append(network[random.Next(network.Length)]);
            }

            var text = builder.ToString();
            var parse = () => BlockedRange.Parse(text);
            parse.Should().NotThrow(text);
            if (BlockedRange.Parse(text) is { } range)
            {
                range.BaseAddress.IsIPv4MappedToIPv6.Should().BeFalse(text);
            }
        }
    }

    private static bool IsUnsafeSegment(string segment) =>
        segment is "." or ".." || segment.Contains('\\', StringComparison.Ordinal) || segment.Contains('/', StringComparison.Ordinal);

    private static IEnumerable<FileNameRules> AllRules() =>
        from portable in new[] { false, true }
        from windows in new[] { false, true }
        select new FileNameRules(portable, MaximumPathLength: 4096, windows);

    private static string Text(Random random)
    {
        var builder = new StringBuilder();
        for (var count = random.Next(0, 12); count > 0; count--)
        {
            builder.Append(Pieces[random.Next(Pieces.Length)]);
        }

        return builder.ToString();
    }

    private static string Escape(string text) =>
        string.Concat(text.Select(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '/' ? character.ToString() : $"\\u{(int)character:X4}"));
}
