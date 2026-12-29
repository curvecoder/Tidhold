namespace Tidhold.Sync;

/// <summary>One entry cannot be synchronised now. The others go on, and the next round tries again.</summary>
public sealed class SyncException : Exception
{
    public SyncException()
    {
    }

    public SyncException(string message)
        : base(message)
    {
    }

    public SyncException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Whether the server refuses the file for its size. Only an administrator can change that.</summary>
    public bool IsTooLarge { get; init; }

    /// <summary>Whether the server takes no more uploads for now, from any computer of the account.</summary>
    public bool IsUploadLimit { get; init; }
}
