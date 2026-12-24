using System.Net;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Tidhold.Server.Push;

internal static class PushRegistration
{
    public static IServiceCollection AddTidholdPush(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = PushOptions.SectionName;
        services.AddOptions<PushOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => IsSubject(options.Subject), $"The setting {section}:Subject must be empty, mailto: followed by an address, or an https address.")
            .Validate(options => options.AllowedServiceHosts.All(IsHostPattern), $"The setting {section}:AllowedServiceHosts must hold host names, each one possibly starting with *.")
            .Validate(options => IsProxy(options.Proxy), $"The setting {section}:Proxy must be empty or an http address without a path.")
            .Validate(options => options.MaximumEndpointLength is >= 64 and <= 4096, $"The setting {section}:MaximumEndpointLength must be between 64 and 4096.")
            .Validate(options => options.MaximumDevicesPerUser >= 1, $"The setting {section}:MaximumDevicesPerUser must be at least 1.")
            .Validate(options => options.DeviceNameMaximumLength is >= 1 and <= 256, $"The setting {section}:DeviceNameMaximumLength must be between 1 and 256.")
            .Validate(options => options.MaximumFailures >= 1, $"The setting {section}:MaximumFailures must be at least 1.")
            .Validate(options => options.TimeToLive >= TimeSpan.Zero, $"The setting {section}:TimeToLive cannot be negative.")
            .Validate(options => options.SendTimeout > TimeSpan.Zero, $"The setting {section}:SendTimeout must be greater than zero.")
            .Validate(options => options.SignatureLifetime > TimeSpan.Zero && options.SignatureLifetime <= PushOptions.MaximumSignatureLifetime, $"The setting {section}:SignatureLifetime must be greater than zero and at most a day.")
            .Validate(options => options.MessagePreviewLength is >= 0 and <= PushOptions.MaximumMessagePreviewLength, $"The setting {section}:MessagePreviewLength must be between 0 and {PushOptions.MaximumMessagePreviewLength}.")
            .Validate(options => options.TestInterval >= TimeSpan.Zero, $"The setting {section}:TestInterval cannot be negative.")
            .Validate(options => options.QueueSize >= 1, $"The setting {section}:QueueSize must be at least 1.")
            .Validate(options => options.Parallelism >= 1, $"The setting {section}:Parallelism must be at least 1.")
            .ValidateOnStart();
        services.AddSingleton<PushTestLimiter>();
        services.AddSingleton<PushQueue>();
        services.AddSingleton<PushServerKeys>();
        services.AddSingleton<IInterceptor, PushActivityInterceptor>();
        services.AddScoped<PushSender>();
        services.AddScoped<PushDeviceRegistry>();
        services.AddScoped<PushDelivery>();
        services.AddHostedService<PushWorker>();

        // A redirect would take the notification to a host the list never allowed.
        services.AddHttpClient(PushSender.HttpClientName).ConfigurePrimaryHttpMessageHandler(provider =>
        {
            var proxy = configuration.GetSection(section).Get<PushOptions>()?.Proxy;
            return new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseProxy = !string.IsNullOrWhiteSpace(proxy),
                Proxy = string.IsNullOrWhiteSpace(proxy) ? null : new WebProxy(new Uri(proxy)),
            };
        });
        return services;
    }

    public static IEndpointRouteBuilder MapTidholdPush(this IEndpointRouteBuilder endpoints) => endpoints.MapPushEndpoints();

    private static bool IsSubject(string subject) =>
        string.IsNullOrEmpty(subject)
        || (subject.StartsWith("mailto:", StringComparison.Ordinal) && subject.Length > "mailto:".Length && subject.Contains('@', StringComparison.Ordinal))
        || (Uri.TryCreate(subject, UriKind.Absolute, out var uri) && string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal));

    private static bool IsHostPattern(string pattern)
    {
        var host = pattern.StartsWith("*.", StringComparison.Ordinal) ? pattern[2..] : pattern;
        return Uri.CheckHostName(host) == UriHostNameType.Dns && host.Contains('.', StringComparison.Ordinal);
    }

    private static bool IsProxy(string proxy) =>
        string.IsNullOrEmpty(proxy)
        || (Uri.TryCreate(proxy, UriKind.Absolute, out var uri)
            && string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal)
            && string.Equals(uri.AbsolutePath, "/", StringComparison.Ordinal) && uri.Query.Length == 0 && uri.UserInfo.Length == 0);
}
