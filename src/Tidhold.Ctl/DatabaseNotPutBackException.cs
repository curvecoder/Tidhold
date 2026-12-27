namespace Tidhold.Ctl;

/// <summary>
/// A restore failed and the database that was in use could not be put back. The server must stay stopped: started on what
/// is left, it could create an empty database or read one without its log.
/// </summary>
internal sealed class DatabaseNotPutBackException(string message, Exception innerException) : IOException(message, innerException);
