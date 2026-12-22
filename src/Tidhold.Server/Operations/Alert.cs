namespace Tidhold.Server.Operations;

/// <summary>How urgent an alert is, sent to the channels that can sort or colour alerts by it.</summary>
internal enum AlertSeverity
{
    /// <summary>Nothing is wrong, such as a test notification.</summary>
    Info,

    /// <summary>Something needs a look soon, such as a degraded check or repeated errors.</summary>
    Warning,

    /// <summary>Something is broken, such as a failed check or an update rolled back.</summary>
    Critical,
}

/// <summary>The name of a severity as the webhook and the status of the server write it.</summary>
internal static class AlertSeverityNames
{
    public static string NameOf(AlertSeverity severity) => severity switch
    {
        AlertSeverity.Info => "info",
        AlertSeverity.Critical => "critical",
        _ => "warning",
    };
}

/// <summary>An alert raised and not yet ended, as the status of the server lists it (ADR 0041).</summary>
/// <param name="Title">Title in the language of the alerts.</param>
/// <param name="Since">When it was first raised since the problem began.</param>
internal sealed record PendingAlert(string Key, string Title, string Severity, DateTimeOffset Since);

/// <summary>Something an administrator should know. <paramref name="Key"/> tells repeats of the same problem apart.</summary>
internal sealed record Alert(string Key, string Title, string Message, AlertSeverity Severity = AlertSeverity.Warning);

/// <summary>Outcome of a send on one channel. <paramref name="Error"/> is null when it went through.</summary>
internal sealed record ChannelResult(string Channel, string? Error);
