namespace Tidhold.Sync;

/// <summary>The synchronised folder is not there, or is another one. Nothing is done until the user looks at it.</summary>
public sealed class FolderUnavailableException : Exception
{
    /// <summary>Whether the folder is there with the name another computer gave it.</summary>
    public bool IsOfAnother { get; init; }

    public FolderUnavailableException()
    {
    }

    public FolderUnavailableException(string message)
        : base(message)
    {
    }

    public FolderUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
