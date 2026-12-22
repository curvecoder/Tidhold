using System.Globalization;
using System.Text;

namespace Tidhold.Server.Operations;

/// <summary>Diagnostics and test notification of the administration (ADR 0023).</summary>
internal static class OperationsEndpoints
{
    public static RouteGroupBuilder MapOperationsEndpoints(this RouteGroupBuilder administration)
    {
        administration.MapGet("/diagnostics", (HttpContext context, DiagnosticsReader reader) => reader.ReadAsync(context, context.RequestAborted));
        administration.MapGet("/diagnostics/report", DownloadReportAsync);
        administration.MapPost("/notifications/test", SendTestAsync);
        return administration;
    }

    private static async Task<IResult> DownloadReportAsync(HttpContext context, DiagnosticsReader reader, TimeProvider clock)
    {
        var report = await reader.ReadAsync(context, context.RequestAborted).ConfigureAwait(false);
        var name = string.Create(CultureInfo.InvariantCulture, $"tidhold-diagnostics-{clock.GetUtcNow():yyyyMMdd-HHmmss}.txt");
        return TypedResults.File(Encoding.UTF8.GetBytes(DiagnosticsReader.Format(report)), "text/plain; charset=utf-8", name);
    }

    private static async Task<IResult> SendTestAsync(HttpContext context, AlertDispatcher alerts)
    {
        if (alerts.ConfiguredChannels().Count == 0)
        {
            return TypedResults.Problem(
                $"No notification channel is set: fill in {NtfyOptions.SectionName}, {EmailOptions.SectionName} or {WebhookOptions.SectionName}.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        return TypedResults.Ok(await alerts.SendTestAsync(context.RequestAborted).ConfigureAwait(false));
    }
}
