using Microsoft.Net.Http.Headers;

namespace Tidhold.Server.Network;

/// <summary>Tells a page someone opens in a browser from what a program asks for.</summary>
internal static class BrowserPage
{
    private const string HtmlMediaType = "text/html";

    /// <summary>Whether the request names HTML among what it accepts, as browsers do and programs do not.</summary>
    public static bool IsWanted(HttpRequest request) =>
        request.GetTypedHeaders().Accept.Any(media => media.MediaType.Equals(HtmlMediaType, StringComparison.OrdinalIgnoreCase) && media.Quality is not 0);
}
