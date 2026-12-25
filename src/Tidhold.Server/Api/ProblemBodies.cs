using Microsoft.AspNetCore.Http.HttpResults;

namespace Tidhold.Server.Api;

/// <summary>
/// Gives the API errors that a route or the framework answers without a body the <c>application/problem+json</c> body the
/// API documents describe (ADR 0054). WebDAV, public links and the interface keep their own answers.
/// </summary>
internal static class ProblemBodies
{
    private static readonly PathString Api = "/api";

    // Written whatever the Accept header says: the default page answers plain text to a client that asks for HTML.
    public static IApplicationBuilder UseTidholdProblemBodies(this IApplicationBuilder app) =>
        app.UseWhen(
            context => context.Request.Path.StartsWithSegments(Api, StringComparison.OrdinalIgnoreCase),
            branch => branch.UseStatusCodePages(pages => ProblemOf(pages.HttpContext.Response.StatusCode).ExecuteAsync(pages.HttpContext)));

    // The interface shows the title as it comes, so each one is a sentence with a translation, not the HTTP reason phrase.
    private static ProblemHttpResult ProblemOf(int status) => status switch
    {
        StatusCodes.Status401Unauthorized => TypedResults.Problem(statusCode: status, title: "Sign in to do this."),
        StatusCodes.Status403Forbidden => TypedResults.Problem(statusCode: status, title: "You may not do this."),
        StatusCodes.Status404NotFound => TypedResults.Problem(statusCode: status, title: "This item does not exist, or you cannot see it."),
        _ => TypedResults.Problem(statusCode: status, title: "The server refused the request."),
    };
}
