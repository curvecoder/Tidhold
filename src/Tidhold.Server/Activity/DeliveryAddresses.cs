using System.Net.Mail;
using System.Text.RegularExpressions;

namespace Tidhold.Server.Activity;

/// <summary>An e-mail address a user's digests go to: one bare address, without a display name.</summary>
internal sealed record EmailAddress
{
    /// <summary>Longest address a mail server accepts (RFC 5321 path limit).</summary>
    public const int MaximumLength = 254;

    private EmailAddress(string value) => Value = value;

    public string Value { get; }

    /// <summary>The address, or null when <paramref name="text"/> is not one bare address both .NET and MimeKit read the same.</summary>
    public static EmailAddress? Parse(string? text) =>
        text is { Length: > 0 and <= MaximumLength }
        && MailAddress.TryCreate(text, out var address)
        && string.Equals(address.Address, text, StringComparison.Ordinal)
        && MimeKit.MailboxAddress.TryParse(text, out _)
            ? new EmailAddress(text)
            : null;

    public override string ToString() => Value;
}

/// <summary>
/// A topic name on the server's ntfy server. Only letters, digits, '-' and '_': the server builds the address from it, so a
/// user can never send a digest to another path or host.
/// </summary>
internal sealed partial record NtfyTopic
{
    /// <summary>Longest topic name ntfy accepts.</summary>
    public const int MaximumLength = 64;

    private NtfyTopic(string value) => Value = value;

    public string Value { get; }

    /// <summary>The topic, or null when <paramref name="text"/> is not a topic name of at least <paramref name="minimumLength"/> characters.</summary>
    public static NtfyTopic? Parse(string? text, int minimumLength = 1) =>
        text is not null && text.Length >= minimumLength && Pattern().IsMatch(text) ? new NtfyTopic(text) : null;

    public override string ToString() => Value;

    // \z rather than $, which would also accept a name followed by a line break.
    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,64}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Pattern();
}
