using System.Diagnostics.CodeAnalysis;
using Tidhold.Server.Data;

namespace Tidhold.Server.Settings;

/// <summary>Settings and restart in the administration (ADR 0024).</summary>
internal static class SettingsEndpoints
{
    public static RouteGroupBuilder MapSettingsEndpoints(this RouteGroupBuilder administration)
    {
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

    private static async Task<IResult> SetAsync(
        HttpContext context, string key, SettingChange change, SettingsCatalog catalog, SettingsEditor editor, StoredSettings stored, TidholdDbContext database)
    {
        if (!TryFindEditable(catalog, key, out var setting, out var refusal))
        {
            return refusal;
        }

        if (stored.IgnoresStored)
        {
            return TypedResults.Problem(
                $"{SettingsOptions.SectionName}:IgnoreStored is true in the settings file: changes made here would not apply.",
                statusCode: StatusCodes.Status409Conflict);
        }

        var failures = await editor.SetAsync(database, setting, change.Value ?? string.Empty, AuthorOf(context), context.RequestAborted).ConfigureAwait(false);
        return failures.Count == 0
            ? TypedResults.NoContent()
            : TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["value"] = [.. failures] });
    }

    private static async Task<IResult> ResetAsync(HttpContext context, string key, SettingsCatalog catalog, SettingsEditor editor, TidholdDbContext database)
    {
        if (!TryFindEditable(catalog, key, out var setting, out var refusal))
        {
            return refusal;
        }

        await editor.ResetAsync(database, setting, AuthorOf(context), context.RequestAborted).ConfigureAwait(false);
        return TypedResults.NoContent();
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
