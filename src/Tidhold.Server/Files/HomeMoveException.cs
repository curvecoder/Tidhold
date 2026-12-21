namespace Tidhold.Server.Files;

/// <summary>A move of a home cannot go on. The message is shown to the administrator (ADR 0013).</summary>
public sealed class HomeMoveException : Exception
{
    /// <summary>Creates the exception with no message.</summary>
    public HomeMoveException()
    {
    }

    /// <summary>Creates the exception with the message shown to the administrator.</summary>
    /// <param name="message">What stopped the move.</param>
    public HomeMoveException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with the message shown to the administrator and the error behind it.</summary>
    /// <param name="message">What stopped the move.</param>
    /// <param name="innerException">The error behind it.</param>
    public HomeMoveException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
