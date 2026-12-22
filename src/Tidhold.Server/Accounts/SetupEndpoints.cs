using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;
using Tidhold.Server.Passwords;
using Tidhold.Server.Security;

namespace Tidhold.Server.Accounts;

/// <summary>Creation of the first administrator with the setup code.</summary>
internal static class SetupEndpoints
{
    public static RouteGroupBuilder MapSetupEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/setup", CreateAdministratorAsync).AllowAnonymous();
        return api;
    }

    private static async Task<Results<Created, ValidationProblem, ProblemHttpResult>> CreateAdministratorAsync(
        HttpContext context,
        SetupRequest request,
        AccountInputLimits limits,
        SetupCode setupCode,
        SetupCodeFile setupCodeFile,
        ClientFailureRecorder failures,
        UserManager<TidholdUser> users,
        SignInManager<TidholdUser> signIn,
        TidholdDbContext database,
        PasswordHashingGate hashing)
    {
        // Once set up, answer at once instead of queueing behind the gate.
        if (!setupCode.IsActive)
        {
            return AlreadySetUp();
        }

        if (limits.Check(request) is { } tooLong)
        {
            return TypedResults.ValidationProblem(tooLong);
        }

        await setupCode.CreationGate.WaitAsync(context.RequestAborted).ConfigureAwait(false);
        try
        {
            if (await users.Users.AnyAsync(context.RequestAborted).ConfigureAwait(false))
            {
                return AlreadySetUp();
            }

            if (failures.RetryAfter(context) is not null)
            {
                failures.RecordBlocked(context);
                return TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests, detail: "Too many failed attempts from this address.");
            }

            if (!setupCode.Matches(request.SetupCode))
            {
                failures.RecordFailure(context, SecurityEventKind.SetupCodeRejected);
                return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, detail: "The setup code is not the one written in the server log and data folder.");
            }

            var (user, created) = await hashing.RunAsync(
                () => CreateAdministratorAccountAsync(users, database, request, context.RequestAborted),
                context.RequestAborted).ConfigureAwait(false);
            if (!created.Succeeded)
            {
                return TypedResults.ValidationProblem(IdentityErrors.ToDictionary(created));
            }

            await signIn.SignInAsync(user, isPersistent: false).ConfigureAwait(false);
            setupCode.Deactivate();
            setupCodeFile.Delete();

            return TypedResults.Created("/api/account");
        }
        finally
        {
            setupCode.CreationGate.Release();
        }
    }

    // One transaction: an account without the administrator role would close the setup and leave no administrator.
    private static async Task<(TidholdUser User, IdentityResult Result)> CreateAdministratorAccountAsync(
        UserManager<TidholdUser> users,
        TidholdDbContext database,
        SetupRequest request,
        CancellationToken cancellationToken)
    {
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var user = new TidholdUser { UserName = request.UserName, DisplayName = request.DisplayName };
            var result = await users.CreateAsync(user, request.Password).ConfigureAwait(false);
            if (result.Succeeded)
            {
                result = await users.AddToRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false);
            }

            if (result.Succeeded)
            {
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            return (user, result);
        }
    }

    private static ProblemHttpResult AlreadySetUp() =>
        TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: "The instance is already set up.");
}
