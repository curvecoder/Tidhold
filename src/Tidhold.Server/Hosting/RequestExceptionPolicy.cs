namespace Tidhold.Server.Hosting;

/// <summary>How the exception handler answers and logs an exception that ends a request.</summary>
internal static class RequestExceptionPolicy
{
    /// <summary>
    /// A body that is not valid JSON, misses a field or is larger than its route allows is the client's mistake: ASP.NET Core
    /// marks it with its 4xx status, which the handler would otherwise turn into a 500.
    /// </summary>
    public static int StatusCodeOf(Exception exception) =>
        exception is BadHttpRequestException badRequest ? badRequest.StatusCode : StatusCodes.Status500InternalServerError;

    /// <summary>Whether the handler should log the exception as an error with its stack trace.</summary>
    public static bool IsServerFault(Exception exception) => exception is not BadHttpRequestException;
}
