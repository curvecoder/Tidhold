namespace Tidhold.Sync.Local;

/// <summary>Which version of a file kept twice stays (ADR 0079).</summary>
public enum ConflictChoice
{
    /// <summary>The one that has the name of the file. The copy goes to the trash.</summary>
    Original,

    /// <summary>The copy set aside, which takes the name back. The other one goes to the trash.</summary>
    Copy,

    /// <summary>Both, as they are. The user is no longer told of them.</summary>
    Both,
}
