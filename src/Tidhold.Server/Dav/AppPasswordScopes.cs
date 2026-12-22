using System.Security.Claims;

namespace Tidhold.Server.Dav;

/// <summary>The words the API uses for what an app password opens, and the claim that carries it (ADR 0045).</summary>
internal static class AppPasswordScopes
{
    /// <summary>Claim present when the signed-in app password opens the calendars and address books instead of the files.</summary>
    public const string ClaimType = "tidhold:dav-scope";

    public const string FilesText = "files";

    public const string CalendarsText = "calendars";

    public static string Text(AppPasswordScope scope) => scope == AppPasswordScope.Calendars ? CalendarsText : FilesText;

    /// <summary>The scope a request names: files when it names none, null when the word is unknown.</summary>
    public static AppPasswordScope? Parse(string? text) => text switch
    {
        null or "" or FilesText => AppPasswordScope.Files,
        CalendarsText => AppPasswordScope.Calendars,
        _ => null,
    };

    /// <summary>Whether the signed-in app password opens the calendars and address books.</summary>
    public static bool OpensCalendars(ClaimsPrincipal user) =>
        user.HasClaim(claim => string.Equals(claim.Type, ClaimType, StringComparison.Ordinal) && string.Equals(claim.Value, CalendarsText, StringComparison.Ordinal));
}
