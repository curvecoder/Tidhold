namespace Tidhold.Sync.Remote;

/// <summary>Why no request can succeed for now.</summary>
public enum ServerProblem
{
    /// <summary>The network or the server does not answer, or asks to wait.</summary>
    Unreachable,

    /// <summary>The app password was refused: revoked, mistyped, or its account disabled.</summary>
    SignInRefused,

    /// <summary>The address answers, but not as a Tidhold server that can synchronise.</summary>
    NotSupported,

    /// <summary>The disk that holds the files is not there.</summary>
    FilesUnavailable,

    /// <summary>The folder of Tidhold that goes with this one was renamed or deleted there.</summary>
    FolderGone,

    /// <summary>The share is no longer given to the account, or its owner deleted what it shared.</summary>
    ShareGone,
}

/// <summary>The round stops here, and another one is tried later.</summary>
public sealed class ServerUnavailableException : Exception
{
    public ServerUnavailableException()
    {
    }

    public ServerUnavailableException(string message)
        : base(message)
    {
    }

    public ServerUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public ServerUnavailableException(ServerProblem problem, string message, TimeSpan? retryAfter = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Problem = problem;
        RetryAfter = retryAfter;
    }

    public ServerProblem Problem { get; }

    /// <summary>Time the server asked to wait.</summary>
    public TimeSpan? RetryAfter { get; }
}
