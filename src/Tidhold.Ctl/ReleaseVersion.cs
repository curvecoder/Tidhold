namespace Tidhold.Ctl;

/// <summary>
/// The version of a release, also the name of its folder: it starts with a digit and holds only letters, digits, dots,
/// hyphens and plus signs, so that it can never name another folder.
/// </summary>
internal sealed record ReleaseVersion
{
    private const int MaximumLength = 64;

    private ReleaseVersion(string value) => Value = value;

    public string Value { get; }

    public static ReleaseVersion? TryParse(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > MaximumLength || !char.IsAsciiDigit(text[0]) || text.Contains("..", StringComparison.Ordinal))
        {
            return null;
        }

        return text.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '+') ? new ReleaseVersion(text) : null;
    }

    /// <summary>
    /// True when this version ranks before <paramref name="other"/> by Semantic Versioning 2.0: numbers compare as
    /// numbers, a pre-release ranks before its release, and build metadata after a plus sign is ignored.
    /// </summary>
    public bool IsOlderThan(ReleaseVersion? other) => other is not null && Compare(Value, other.Value) < 0;

    public override string ToString() => Value;

    private static int Compare(string left, string right)
    {
        var (leftCore, leftLabel) = Split(left);
        var (rightCore, rightLabel) = Split(right);
        var byCore = CompareIdentifiers(leftCore, rightCore);
        if (byCore != 0)
        {
            return byCore;
        }

        return (leftLabel, rightLabel) switch
        {
            (null, null) => 0,
            (null, _) => 1,
            (_, null) => -1,
            _ => CompareIdentifiers(leftLabel, rightLabel),
        };
    }

    private static (string[] Core, string[]? Label) Split(string version)
    {
        var withoutBuild = version.Split('+', 2)[0];
        var parts = withoutBuild.Split('-', 2);
        return (parts[0].Split('.'), parts.Length == 2 ? parts[1].Split('.') : null);
    }

    // Numeric identifiers rank below alphanumeric ones. A shorter list ranks first when the common part is equal.
    private static int CompareIdentifiers(string[] left, string[] right)
    {
        foreach (var (first, second) in left.Zip(right))
        {
            var byIdentifier = (ulong.TryParse(first, out var firstNumber), ulong.TryParse(second, out var secondNumber)) switch
            {
                (true, true) => firstNumber.CompareTo(secondNumber),
                (true, false) => -1,
                (false, true) => 1,
                _ => string.CompareOrdinal(first, second),
            };
            if (byIdentifier != 0)
            {
                return byIdentifier;
            }
        }

        return left.Length.CompareTo(right.Length);
    }
}
