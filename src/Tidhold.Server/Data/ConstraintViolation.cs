using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Tidhold.Server.Data;

/// <summary>Recognizes a write refused by a unique index or key, which two concurrent requests can both reach after checking.</summary>
internal static class ConstraintViolation
{
    // SQLITE_CONSTRAINT: https://www.sqlite.org/rescode.html#constraint
    private const int SqliteConstraint = 19;

    public static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqliteException { SqliteErrorCode: SqliteConstraint };
}
