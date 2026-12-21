using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;

namespace Tidhold.Server.Administration;

/// <summary>
/// Keeps at least one active administrator: an account that is neither disabled nor deleted and holds the role (ADR 0036).
/// </summary>
/// <remarks>
/// The check and the change run in one SQLite write transaction. Entity Framework opens it with <c>BEGIN IMMEDIATE</c>,
/// which takes the database's write lock at once, so a second administrator changing the role at the same moment waits
/// for the first change to be committed and then counts without it. A lock in the process would not cover <c>tidholdctl</c>,
/// which writes to the same file from another process.
/// </remarks>
internal sealed class LastAdministratorCheck(TidholdDbContext database)
{
    private static readonly string AdministratorRole = AccountRoles.Administrator.ToUpperInvariant();

    /// <summary>Starts the transaction that must hold both <see cref="IsLastActiveAdministratorAsync"/> and the change.</summary>
    public Task<IDbContextTransaction> BeginAsync(CancellationToken cancellationToken) => database.Database.BeginTransactionAsync(cancellationToken);

    /// <summary>
    /// True when <paramref name="userId"/> is the only active administrator, so that disabling, deleting or demoting it
    /// would leave none.
    /// </summary>
    public async Task<bool> IsLastActiveAdministratorAsync(Guid userId, CancellationToken cancellationToken)
    {
        var active = await database.UserRoles
            .Where(link => database.Roles.Any(role => role.Id == link.RoleId && role.NormalizedName == AdministratorRole))
            .Join(database.Users.Where(user => !user.IsDisabled), link => link.UserId, user => user.Id, (_, user) => user.Id)
            .Take(2)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return active is [var only] && only == userId;
    }

    /// <summary>The answer to a change refused because it would leave no active administrator.</summary>
    public static ProblemHttpResult Refusal() => TypedResults.Problem(
        detail: "This would leave no active administrator. Make another account an administrator first.",
        statusCode: StatusCodes.Status409Conflict);
}
