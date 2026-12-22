using System.Text;
using Microsoft.Net.Http.Headers;
using Tidhold.Server.Api;
using Tidhold.Server.Links;
using Tidhold.Server.Localization;

namespace Tidhold.Server.Network;

/// <summary>Marks a route that hands out the anti-forgery token, whose cookie is sent over HTTPS only.</summary>
internal sealed class AntiforgeryTokenRoute
{
    public static readonly AntiforgeryTokenRoute Instance = new();

    private AntiforgeryTokenRoute()
    {
    }
}

/// <summary>
/// Answers a clear 400 when the server is opened in plain HTTP, straight on its port or through a proxy that is not declared
/// (ADR 0048). The session and anti-forgery cookies are sent over HTTPS only, so the interface cannot work there and ASP.NET
/// Core would answer a bare 500. Only what needs those cookies is refused: a page a browser opens, a write of the API and the
/// route that hands out the anti-forgery token. The health routes, the files of the interface, WebDAV, the public link
/// downloads and a call of the API without a session answer as before, since tidholdctl and the monitoring use them on the
/// server's own address.
/// </summary>
internal static class PlainHttpGuard
{
    private const string HtmlMediaType = "text/html";

    public static IApplicationBuilder UseTidholdPlainHttpGuard(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (!Refuses(context))
            {
                await next(context).ConfigureAwait(false);
                return;
            }

            await AnswerAsync(context).ConfigureAwait(false);
        });

    private static bool Refuses(HttpContext context)
    {
        var request = context.Request;
        if (request.IsHttps || request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            // A call signed in with an API token carries no cookie: the scheme is the caller's choice, as for WebDAV.
            return !ApiTokenAuthenticationHandler.IsTokenRequest(context.User)
                && (!IsSafe(request.Method) || context.GetEndpoint()?.Metadata.GetMetadata<AntiforgeryTokenRoute>() is not null);
        }

        return (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method)) && AcceptsHtml(request);
    }

    private static Task AnswerAsync(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) || !AcceptsHtml(context.Request))
        {
            return TypedResults.Problem(
                    detail: "This address reaches the server directly, in plain HTTP. Tidhold signs people in through HTTPS only, behind its reverse proxy. Open its HTTPS address instead, the one that starts with https://. If this request comes from the reverse proxy itself, declare the address of the proxy in the setting Tidhold:ReverseProxy:KnownProxies and make the proxy send the header X-Forwarded-Proto.",
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Open Tidhold through its HTTPS address")
                .ExecuteAsync(context);
        }

        var texts = context.RequestServices.GetRequiredService<ServerTexts>();
        var t = new LinkPageText(texts, texts.LanguageOf(context.Request));
        var html = PublicLinkPageRenderer.Message(
            t,
            t.T("Open Tidhold through its HTTPS address"),
            t.T("This address reaches the server directly, in plain HTTP. Tidhold signs people in through HTTPS only, behind its reverse proxy. Open its HTTPS address instead, the one that starts with https://."),
            t.T("If this request comes from the reverse proxy itself, declare the address of the proxy in the setting Tidhold:ReverseProxy:KnownProxies and make the proxy send the header X-Forwarded-Proto."));
        return Results.Content(html, "text/html; charset=utf-8", Encoding.UTF8, StatusCodes.Status400BadRequest).ExecuteAsync(context);
    }

    private static bool AcceptsHtml(HttpRequest request) =>
        request.GetTypedHeaders().Accept.Any(media => media.MediaType.Equals(HtmlMediaType, StringComparison.OrdinalIgnoreCase) && media.Quality is not 0);

    private static bool IsSafe(string method) => HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
}
