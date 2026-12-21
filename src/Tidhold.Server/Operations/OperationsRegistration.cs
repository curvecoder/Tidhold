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
                settings => settings.Security != MailKit.Security.SecureSocketOptions.None || string.IsNullOrEmpty(settings.Password),
                $"{EmailOptions.SectionName}:Security cannot be None with a password: it would cross the network in clear.")
            .Validate(settings => settings.Port is > 0 and <= 65535, $"{EmailOptions.SectionName}:Port must be between 1 and 65535.")
            .ValidateOnStart();
        services.AddHttpClient(NtfyChannel.HttpClientName);
        services.AddSingleton<INotificationChannel, NtfyChannel>();
        services.AddSingleton<IMailSubmitter, SmtpSubmitter>();
        services.AddSingleton<INotificationChannel, EmailChannel>();
        services.AddSingleton<AlertDispatcher>();
        services.AddSingleton<ErrorCounter>();
        services.AddSingleton<ILoggerProvider, ErrorCountingLoggerProvider>();
        services.AddSingleton<OperationsWatch>();
        services.AddSingleton<DiagnosticsReader>();
        services.AddHostedService<OperationsMonitor>();
        return services;
    }

    private static bool IsTopicAddress(string url) =>
        string.IsNullOrEmpty(url) || (Uri.TryCreate(url, UriKind.Absolute, out var address) && (string.Equals(address.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) || IsSecureAddress(url)));

    private static bool IsSecureAddress(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var address) && string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal);

    private static bool IsEmailComplete(EmailOptions email) =>
        string.IsNullOrEmpty(email.Host)
        || (MimeKit.MailboxAddress.TryParse(email.From, out _) && email.To.Length > 0 && email.To.All(address => MimeKit.MailboxAddress.TryParse(address, out _)));
}
