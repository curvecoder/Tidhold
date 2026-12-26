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
}
