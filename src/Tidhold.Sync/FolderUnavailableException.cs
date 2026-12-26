namespace Tidhold.Sync;

/// <summary>The synchronised folder is not there, or is another one. Nothing is done until the user looks at it.</summary>
public sealed class FolderUnavailableException : Exception
{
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
