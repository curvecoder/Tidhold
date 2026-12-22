namespace Tidhold.Server.Operations;

/// <summary>A way to reach the administrator: ntfy, e-mail, webhook.</summary>
internal interface INotificationChannel
{
    /// <summary>Name shown in the diagnostics and in the results of a test.</summary>
    string Name { get; }

    /// <summary>Whether the settings of the channel are filled in. An empty channel is skipped.</summary>
    bool IsConfigured { get; }

    /// <summary>Sends the alert. A refusal or an unreachable server throws <see cref="NotificationException"/>.</summary>
    Task SendAsync(Alert alert, CancellationToken cancellationToken);
}

/// <summary>A channel could not deliver an alert. The message says why, without any secret.</summary>
public sealed class NotificationException(string message, Exception? inner = null) : Exception(message, inner);
