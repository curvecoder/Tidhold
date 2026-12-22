using System.Security.Cryptography;
using System.Text;

namespace Tidhold.Server.Calendars;

/// <summary>
/// The <c>UID</c> an imported card without one receives, derived from its content (ADR 0049). The same card imported again
/// gets the same <c>UID</c>, so it is found instead of being added twice, and two different cards never share one. Feed it
/// the lines of one card, then take the <c>UID</c>, which starts the next card afresh.
/// </summary>
internal sealed class PimDerivedUid : IDisposable
{
    /// <summary>The start of every derived <c>UID</c>: a URI, which vCard 4.0 expects, and plain text for vCard 3.0.</summary>
    public const string Prefix = "urn:tidhold:import:";

    /// <summary>
    /// Properties an export rewrites each time without the card changing: the time of the export and the program that wrote
    /// it. Left out, a fresh export of an unchanged card still finds the card already imported.
    /// </summary>
    private static readonly string[] VolatileProperties = ["REV", "PRODID"];

    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    /// <summary>Adds a line of the card, unfolded so that a card folded at another width keeps its <c>UID</c>.</summary>
    public void Add(PimFileLine line)
    {
        if (line.Content is { } content && IsVolatile(content.Name))
        {
            return;
        }

        var unfolded = line.Raw.Replace("\r\n ", string.Empty, StringComparison.Ordinal).Replace("\r\n\t", string.Empty, StringComparison.Ordinal);
        _hash.AppendData(Encoding.UTF8.GetBytes(unfolded.TrimEnd() + PimFileSplitter.LineEnd));
    }

    /// <summary>The <c>UID</c> of the lines added since the last call.</summary>
    public string Take() => Prefix + Convert.ToHexStringLower(_hash.GetHashAndReset());

    public void Dispose() => _hash.Dispose();

    // A property may carry a group, as in item1.REV, which does not change what it is.
    private static bool IsVolatile(string name) =>
        VolatileProperties.Contains(name[(name.LastIndexOf('.') + 1)..], StringComparer.OrdinalIgnoreCase);
}
