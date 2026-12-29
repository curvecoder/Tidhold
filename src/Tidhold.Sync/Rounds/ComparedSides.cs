using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Rounds;

/// <summary>What a comparison works on.</summary>
/// <param name="Snapshot">The entries of both sides that something may have to be done about.</param>
/// <param name="Conflicts">Files kept twice because both sides changed them.</param>
/// <param name="AgreedEntries">How many entries both sides agreed on, with those that are not in the snapshot.</param>
/// <param name="AgreedFiles">How many of them are files.</param>
internal sealed record ComparedSides(SyncSnapshot Snapshot, IReadOnlyList<string> Conflicts, int AgreedEntries, int AgreedFiles);
