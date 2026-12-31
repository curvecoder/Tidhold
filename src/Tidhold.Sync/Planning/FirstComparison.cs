namespace Tidhold.Sync.Planning;

/// <summary>What becomes of the files a folder already held when it was linked, until the first plan ran to its end (ADR 0079).</summary>
internal enum FirstComparison
{
    /// <summary>Both versions of a file that differs are kept, and a file the server does not have is sent.</summary>
    KeepsBoth,

    /// <summary>The server is right. The files only the computer has wait for the answer of the user.</summary>
    ServerIsRight,

    /// <summary>The server is right, and the user wants the files only the computer has to be sent.</summary>
    ServerIsRightAndRestIsSent,
}
