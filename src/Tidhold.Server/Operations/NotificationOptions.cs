using MailKit.Security;
using Tidhold.Server.Settings;

namespace Tidhold.Server.Operations;

/// <summary>Settings of the alerts sent to the administrator (section <c>Tidhold:Notifications</c>, ADR 0023).</summary>
[AppliesAtOnce]
internal sealed class NotificationOptions
{
    public const string SectionName = "Tidhold:Notifications";

    /// <summary>Time between two runs of the health checks and of the error count.</summary>
    [ReadAtStart]
    [WaitedFor]
    public TimeSpan CheckInterval { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Time before the same alert is sent again while its problem lasts.</summary>
    public TimeSpan RepeatInterval { get; init; } = TimeSpan.FromHours(6);

    /// <summary>Errors logged within <see cref="ErrorWindow"/> that raise an alert, and 0 turns this alert off.</summary>
    public int ErrorThreshold { get; init; } = 20;

    /// <summary>Time over which errors are counted.</summary>
    public TimeSpan ErrorWindow { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>Language the alerts are written in, a tag such as <c>en</c> or <c>fr</c> with a translation file (ADR 0031).</summary>
    public string Language { get; init; } = "en";

    /// <summary>Longest time one channel may take to send an alert.</summary>
    public TimeSpan SendTimeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Time without a backup that passed its check before the backup check reports it (ADR 0050), and zero turns this
    /// alert off. A failed backup is reported at once, whatever this setting.
    /// </summary>
    public TimeSpan BackupMaximumAge { get; init; } = TimeSpan.FromDays(2);
}

/// <summary>ntfy channel (<c>Tidhold:Notifications:Ntfy</c>).</summary>
[AppliesAtOnce]
internal sealed class NtfyOptions
{
    public const string SectionName = NotificationOptions.SectionName + ":Ntfy";

    /// <summary>Address of the topic, for example <c>https://ntfy.sh/my-topic</c>. Empty turns the channel off.</summary>
    public string Url { get; init; } = string.Empty;

    /// <summary>Access token of a protected topic. Empty sends without one.</summary>
    public string AccessToken { get; init; } = string.Empty;
}

/// <summary>E-mail channel (<c>Tidhold:Notifications:Email</c>).</summary>
[AppliesAtOnce]
internal sealed class EmailOptions
{
    public const string SectionName = NotificationOptions.SectionName + ":Email";

    /// <summary>Name of the mail server. Empty turns the channel off.</summary>
    public string Host { get; init; } = string.Empty;

    /// <summary>Port of the mail server: 587 for STARTTLS, 465 for TLS from the start.</summary>
    public int Port { get; init; } = 587;

    /// <summary>How the connection is encrypted: <c>StartTls</c>, <c>SslOnConnect</c> or <c>None</c> (only without a password).</summary>
    public SecureSocketOptions Security { get; init; } = SecureSocketOptions.StartTls;

    /// <summary>Account on the mail server. Empty sends without signing in.</summary>
    public string UserName { get; init; } = string.Empty;

    /// <summary>Password of that account.</summary>
    public string Password { get; init; } = string.Empty;

    /// <summary>Sender address of the alerts.</summary>
    public string From { get; init; } = string.Empty;

    /// <summary>Addresses that receive the alerts.</summary>
    public string[] To { get; set; } = [];
}

/// <summary>Webhook channel (<c>Tidhold:Notifications:Webhook</c>): posts each alert as JSON to an address the administrator chose.</summary>
[AppliesAtOnce]
internal sealed class WebhookOptions
{
    public const string SectionName = NotificationOptions.SectionName + ":Webhook";

    /// <summary>Highest value of <see cref="Attempts"/>, so that one alert cannot keep the channel busy for long.</summary>
    public const int MaximumAttempts = 10;

    /// <summary>Address the alerts are posted to, for example a Home Assistant webhook. Empty turns the channel off.</summary>
    public string Url { get; init; } = string.Empty;

    /// <summary>Key of the HMAC-SHA256 signature sent with each alert. Empty sends no signature.</summary>
    public string SigningSecret { get; init; } = string.Empty;

    /// <summary>Name of this server in the alerts, so that one receiver can tell servers apart. Empty uses the machine name.</summary>
    public string ServerName { get; init; } = string.Empty;

    /// <summary>Tries for one alert, the first one included.</summary>
    public int Attempts { get; init; } = 3;

    /// <summary>Wait between two tries.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Longest time one try may take.</summary>
    public TimeSpan AttemptTimeout { get; init; } = TimeSpan.FromSeconds(4);
}
