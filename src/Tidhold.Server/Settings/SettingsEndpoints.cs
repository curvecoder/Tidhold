using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;

namespace Tidhold.Server.Settings;

/// <summary>Settings, re-authentication and restart in the administration (ADR 0024, ADR 0037).</summary>
internal static class SettingsEndpoints
{
    /// <summary>Problem type of a sensitive change asked without a recent re-authentication, which the interface answers with its dialog.</summary>
    public const string ReauthenticationRequired = "reauthentication-required";

    public static RouteGroupBuilder MapSettingsEndpoints(this RouteGroupBuilder administration)
    {
        administration.MapPost("/reauthentication", ReauthenticateAsync);
        administration.MapPost("/reauthentication/passkey-options", (HttpContext context, ReauthenticationService reauthentication) => reauthentication.PasskeyOptionsAsync(context));
        administration.MapGet("/settings", (SettingsEditor editor) => TypedResults.Ok(editor.List()));
        administration.MapPut("/settings/{*key}", SetAsync);
        administration.MapDelete("/settings/{*key}", ResetAsync);
        administration.MapPost("/restart", (IServerRestart restart) =>
        {
            restart.Request();
            return TypedResults.Accepted((string?)null);
        });
        return administration;
    }

    private static async Task<IResult> ReauthenticateAsync(
        HttpContext context, ReauthenticationRequest request, AccountInputLimits limits, ReauthenticationService reauthentication)
    {
        if (limits.Check(request) is { } tooLong)
        {
            return TypedResults.ValidationProblem(tooLong);
        }

        return await reauthentication.ConfirmAsync(context, request).ConfigureAwait(false) ?? TypedResults.NoContent();
    }

    private static async Task<IResult> SetAsync(
        HttpContext context,
        string key,
        SettingChange change,
        SettingsCatalog catalog,
        SettingsEditor editor,
        StoredSettings stored,
        SettingChangeReporter reporter,
        IOptions<SettingsOptions> options,
        TimeProvider clock,
        TidholdDbContext database)
    {
        if (!TryFindEditable(catalog, key, out var setting, out var refusal) || !IsAllowedNow(context, setting, options.Value, clock, out refusal))
        {
            return refusal;
        }

        if (stored.IgnoresStored)
        {
            return TypedResults.Problem(
                $"{SettingsOptions.SectionName}:IgnoreStored is true in the settings file: changes made here would not apply.",
                statusCode: StatusCodes.Status409Conflict);
        }

        var before = editor.ValueOf(setting);
        var failures = await editor.SetAsync(database, setting, change.Value ?? string.Empty, AuthorOf(context), context.RequestAborted).ConfigureAwait(false);
        if (failures.Count > 0)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["value"] = [.. failures] });
        }

        await reporter.ReportAsync(context, setting, before, editor.ValueOf(setting)).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> ResetAsync(
        HttpContext context,
        string key,
        SettingsCatalog catalog,
        SettingsEditor editor,
        SettingChangeReporter reporter,
        IOptions<SettingsOptions> options,
        TimeProvider clock,
        TidholdDbContext database)
    {
        if (!TryFindEditable(catalog, key, out var setting, out var refusal) || !IsAllowedNow(context, setting, options.Value, clock, out refusal))
        {
            return refusal;
        }

        var before = editor.ValueOf(setting);
        await editor.ResetAsync(database, setting, AuthorOf(context), context.RequestAborted).ConfigureAwait(false);
        await reporter.ReportAsync(context, setting, before, editor.ValueOf(setting)).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    /// <summary>A sensitive setting changes only within the lifetime of a re-authentication made in this very session.</summary>
    private static bool IsAllowedNow(HttpContext context, SettingDescriptor setting, SettingsOptions options, TimeProvider clock, [NotNullWhen(false)] out IResult? refusal)
    {
        refusal = setting.IsSensitive && !AccountClaims.ReauthenticatedSince(context.User, clock.GetUtcNow() - options.ReauthenticationLifetime)
            ? TypedResults.Problem("Type your password and second factor again to change this setting.", statusCode: StatusCodes.Status403Forbidden, type: ReauthenticationRequired)
            : null;
        return refusal is null;
    }

    private static string AuthorOf(HttpContext context) => context.User.Identity?.Name ?? string.Empty;

    private static bool TryFindEditable(
        SettingsCatalog catalog,
        string key,
        [NotNullWhen(true)] out SettingDescriptor? setting,
        [NotNullWhen(false)] out IResult? refusal)
    {
        setting = catalog.Find(key);
        refusal = setting switch
        {
            null => TypedResults.NotFound(),
            { IsLocked: true } => TypedResults.Problem($"{setting.Key} can only be changed in the settings file.", statusCode: StatusCodes.Status403Forbidden),
            _ => null,
        };
        return refusal is null;
    }
}
