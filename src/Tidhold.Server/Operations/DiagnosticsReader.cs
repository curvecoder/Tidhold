using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Tidhold.Server.Network;
using Tidhold.Server.Previews;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Operations;

/// <summary>Gathers the diagnostics of the administration page and writes them as a text report (ADR 0023).</summary>
internal sealed partial class DiagnosticsReader(
    HealthCheckService health,
    AlertDispatcher alerts,
    OperationsWatch watch,
    ErrorCounter errors,
    BackupStatusReader backups,
    IOptions<StorageOptions> storage,
    IOptions<ReverseProxyOptions> proxy,
    IOptions<ThumbnailsOptions> thumbnails,
    IOptions<PreviewsOptions> previews,
    PreviewFailureRecord previewFailures)
{
    private const string OriginalForHeader = "X-Original-For";
    private const string ForwardedForHeader = "X-Forwarded-For";

    /// <summary>The version of the running server, as the release was tagged.</summary>
    public static string Version =>
        typeof(DiagnosticsReader).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    /// <summary>When the server process started.</summary>
    public static DateTimeOffset StartedAt()
    {
        using var process = Process.GetCurrentProcess();
        return new DateTimeOffset(process.StartTime.ToUniversalTime(), TimeSpan.Zero);
    }

    public async Task<DiagnosticsReport> ReadAsync(HttpContext context, CancellationToken cancellationToken)
    {
        var report = await health.CheckHealthAsync(cancellationToken).ConfigureAwait(false);
        var backup = await backups.ReadAsync(cancellationToken).ConfigureAwait(false);
        return new DiagnosticsReport(
            Version,
            StartedAt(),
            RuntimeInformation.FrameworkDescription,
            RuntimeInformation.OSDescription,
            Environment.WorkingSet,
            storage.Value.DataDirectory,
            [.. report.Entries.Select(entry => new CheckView(entry.Key, entry.Value.Status.ToString(), entry.Value.Description)).OrderBy(check => check.Name, StringComparer.Ordinal)],
            ProxyOf(context),
            new PreviewsView(!string.IsNullOrEmpty(thumbnails.Value.SandboxCommand), !string.IsNullOrEmpty(previews.Value.LibreOfficePath), previewFailures.Last),
            alerts.ConfiguredChannels(),
            errors.Count,
            watch.LastUpdateFailure,
            backup.Report);
    }

    /// <summary>The report as plain text, for a download an administrator can attach to a question.</summary>
    public static string Format(DiagnosticsReport report)
    {
        var text = new StringBuilder();
        Line(text, $"Tidhold {report.Version}");
        Line(text, $"Started: {report.StartedAt:u}");
        Line(text, $"Runtime: {report.Runtime} on {report.OperatingSystem}");
        Line(text, $"Memory: {report.MemoryBytes / (1024 * 1024)} MB");
        Line(text, $"Data folder: {report.DataDirectory}");
        Line(text, string.Empty);
        Line(text, "Checks");
        foreach (var check in report.Checks)
        {
            Line(text, $"- {check.Name}: {check.Status}{(check.Description is null ? string.Empty : " (" + check.Description + ")")}");
        }

        Line(text, string.Empty);
        Line(text, $"Proxy: forwarding {report.Proxy.Forwarding}, client {report.Proxy.ClientAddress}, scheme {report.Proxy.Scheme}, {report.Proxy.KnownProxies} known proxies, {report.Proxy.KnownNetworks} known networks");
        Line(text, $"Previews: thumbnail sandbox {OnOff(report.Previews.ThumbnailSandbox)}, Office previews {OnOff(report.Previews.OfficePreviews)}");
        if (report.Previews.LastFailure is { } previewFailure)
        {
            Line(text, $"Last failed preview: {previewFailure.Kind} at {previewFailure.At:u} ({OnOneLine(previewFailure.Reason)})");
        }

        Line(text, $"Notifications: {(report.Channels.Count == 0 ? "none" : string.Join(", ", report.Channels))}");
        Line(text, $"Errors in the last window: {report.RecentErrors}");
        if (report.LastUpdateFailure is { } failure)
        {
            Line(text, $"Last failed update: {failure.FailedVersion}, back to {failure.RunningVersion} at {failure.At:u}");
        }

        if (report.LastBackup is { } backup)
        {
            Line(text, $"Last backup: {backup.Result} at {backup.FinishedAt:u}, copy {backup.Copy ?? "none"} in {OnOneLine(backup.Destination ?? string.Empty)}, {backup.SizeBytes} bytes{(backup.Problem is null ? string.Empty : " (" + OnOneLine(backup.Problem) + ")")}");
        }

        return text.ToString();
    }

    private ProxyView ProxyOf(HttpContext context)
    {
        var forwarding = ForwardingOf(context.Request.Headers);
        return new ProxyView(
            ClientAddressFormatter.Format(context.Connection.RemoteIpAddress),
            context.Request.Scheme,
            forwarding,
            proxy.Value.KnownProxies.Length,
            proxy.Value.KnownNetworks.Length);
    }

    // The forwarded headers step adds X-Original-For when it trusts the proxy and leaves X-Forwarded-For alone when it does not.
    private static string ForwardingOf(IHeaderDictionary headers)
    {
        if (headers.ContainsKey(OriginalForHeader))
        {
            return "applied";
        }

        return headers.ContainsKey(ForwardedForHeader) ? "ignored" : "direct";
    }

    private static string OnOff(bool on) => on ? "on" : "off";

    // tidholdctl writes the status in a folder the service can write. A line break in its text would add lines of its own
    // to the report, so every run of control characters becomes one space.
    private static string OnOneLine(string text) => ControlCharacters().Replace(text, " ");

    [GeneratedRegex(@"\p{Cc}+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ControlCharacters();

    private static void Line(StringBuilder text, string line) => text.Append(line).Append('\n');
}
