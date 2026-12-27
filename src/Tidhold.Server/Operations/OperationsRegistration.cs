using MailKit.Security;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Operations;

internal static class OperationsRegistration
{
    public static IServiceCollection AddTidholdOperations(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<NotificationOptions>()
            .Bind(configuration.GetSection(NotificationOptions.SectionName))
            .Validate(settings => settings.CheckInterval > TimeSpan.Zero, $"{NotificationOptions.SectionName}:CheckInterval must be positive.")
            .Validate(settings => settings.RepeatInterval >= TimeSpan.Zero, $"{NotificationOptions.SectionName}:RepeatInterval cannot be negative.")
            .Validate(settings => settings.ErrorThreshold >= 0, $"{NotificationOptions.SectionName}:ErrorThreshold cannot be negative.")
            .Validate(settings => settings.ErrorWindow > TimeSpan.Zero, $"{NotificationOptions.SectionName}:ErrorWindow must be positive.")
            .Validate(settings => settings.SendTimeout > TimeSpan.Zero, $"{NotificationOptions.SectionName}:SendTimeout must be positive.")
            .Validate(settings => settings.BackupMaximumAge >= TimeSpan.Zero, $"{NotificationOptions.SectionName}:BackupMaximumAge cannot be negative.")
            .Validate(settings => Accounts.LanguageTag.TryParse(settings.Language, out _), $"{NotificationOptions.SectionName}:Language must be a language tag such as en or fr.")
            .ValidateOnStart();
        services.AddOptions<NtfyOptions>()
            .Bind(configuration.GetSection(NtfyOptions.SectionName))
            .Validate(settings => IsTopicAddress(settings.Url), $"{NtfyOptions.SectionName}:Url must be an http or https address.")
            .Validate(
                settings => string.IsNullOrEmpty(settings.AccessToken) || IsSecureAddress(settings.Url),
                $"{NtfyOptions.SectionName}:Url must use https when an AccessToken is set: the token would cross the network in clear.")
            .ValidateOnStart();
        services.AddOptions<EmailOptions>()
            .Bind(configuration.GetSection(EmailOptions.SectionName))
            .Validate(IsEmailComplete, $"{EmailOptions.SectionName} needs From and at least one To address when Host is set.")
            .Validate(
                settings => settings.Security is SecureSocketOptions.StartTls or SecureSocketOptions.SslOnConnect || string.IsNullOrEmpty(settings.Password),
                $"{EmailOptions.SectionName}:Security must be StartTls or SslOnConnect with a password: it could cross the network in clear.")
            .Validate(settings => settings.Port is > 0 and <= 65535, $"{EmailOptions.SectionName}:Port must be between 1 and 65535.")
            .ValidateOnStart();
        services.AddOptions<WebhookOptions>()
            .Bind(configuration.GetSection(WebhookOptions.SectionName))
            .Validate(
                settings => IsWebhookAddress(settings.Url),
                $"{WebhookOptions.SectionName}:Url must be an absolute http or https address, without a user name, password or fragment.")
            .Validate(
                settings => settings.Attempts is >= 1 and <= WebhookOptions.MaximumAttempts,
                $"{WebhookOptions.SectionName}:Attempts must be between 1 and {WebhookOptions.MaximumAttempts}.")
            .Validate(settings => settings.RetryDelay >= TimeSpan.Zero, $"{WebhookOptions.SectionName}:RetryDelay cannot be negative.")
            .Validate(settings => settings.AttemptTimeout > TimeSpan.Zero, $"{WebhookOptions.SectionName}:AttemptTimeout must be positive.")
            .ValidateOnStart();

        // A redirect is answered as a failure and never followed: it would hand the alert, and its token or signature, to an
        // address the settings file did not name.
        services.AddHttpClient(NtfyChannel.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddHttpClient(WebhookChannel.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddSingleton<INotificationChannel, NtfyChannel>();
        services.AddSingleton<IMailSubmitter, SmtpSubmitter>();
        services.AddSingleton<INotificationChannel, EmailChannel>();
        services.AddSingleton<INotificationChannel, WebhookChannel>();
        services.AddSingleton<AlertDispatcher>();
        services.AddSingleton<ErrorCounter>();
        services.AddSingleton<ILoggerProvider, ErrorCountingLoggerProvider>();
        services.AddSingleton<OperationsWatch>();
        services.AddSingleton<BackupStatusReader>();
        services.AddSingleton<DiagnosticsReader>();
        services.AddHostedService<OperationsMonitor>();
        return services;
    }

    private static bool IsTopicAddress(string url) =>
        string.IsNullOrEmpty(url) || (Uri.TryCreate(url, UriKind.Absolute, out var address) && (string.Equals(address.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) || IsSecureAddress(url)));

    private static bool IsWebhookAddress(string url) =>
        string.IsNullOrEmpty(url)
        || (Uri.TryCreate(url, UriKind.Absolute, out var address)
            && (string.Equals(address.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) || string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
            && address.UserInfo.Length == 0
            && address.Fragment.Length == 0
            && !url.Contains('#', StringComparison.Ordinal));

    private static bool IsSecureAddress(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var address) && string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal);

    private static bool IsEmailComplete(EmailOptions email) =>
        string.IsNullOrEmpty(email.Host)
        || (MimeKit.MailboxAddress.TryParse(email.From, out _) && email.To.Length > 0 && email.To.All(address => MimeKit.MailboxAddress.TryParse(address, out _)));
}
