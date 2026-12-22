using System.Globalization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Tidhold.Server.Passwords;

/// <summary>
/// Answers 503 with Retry-After when every Argon2id computation stayed taken (ADR 0043). An overload is not an
/// authentication failure: nothing is counted against the account or the address, and nothing reaches the security log
/// that fail2ban reads. The warning is written once per <see cref="PasswordStorageOptions.BusyWarningInterval"/> at most, so
/// a flood of sign-ins does not fill the journal.
/// </summary>
internal sealed partial class PasswordHashingBusyHandler(IProblemDetailsService problems, BusyWarningThrottle throttle, ILogger<PasswordHashingBusyHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not PasswordHashingBusyException busy)
        {
            return false;
        }

        if (throttle.Refuse() is { } refused)
        {
            LogBusy(logger, httpContext.Request.Path, refused);
        }

        httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        httpContext.Response.Headers.RetryAfter = ((long)busy.RetryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "The server is busy. Try again in a moment.",
            },
        }).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Every password hash computation stayed taken: {Path} was answered 503. Requests answered 503 since the last warning: {Refused}. Raise Tidhold:Passwords:MaximumConcurrentHashes if memory allows.")]
    private static partial void LogBusy(ILogger logger, PathString path, long refused);
}
