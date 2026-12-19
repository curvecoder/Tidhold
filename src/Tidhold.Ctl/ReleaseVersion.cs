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

    public override string ToString() => Value;
}
