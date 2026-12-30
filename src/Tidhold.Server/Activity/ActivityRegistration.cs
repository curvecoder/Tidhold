namespace Tidhold.Server.Activity;

internal static class ActivityRegistration
{
    public static IServiceCollection AddTidholdActivity(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = ActivityOptions.SectionName;
        services.AddOptions<ActivityOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => options.GroupingWindow >= TimeSpan.Zero, $"The setting {section}:GroupingWindow cannot be negative.")
            .Validate(options => options.ExpiryNotice >= TimeSpan.Zero, $"The setting {section}:ExpiryNotice cannot be negative.")
            .Validate(options => options.RetentionDays >= 1, $"The setting {section}:RetentionDays must be at least 1.")
            .Validate(options => options.MaximumListed >= 1, $"The setting {section}:MaximumListed must be at least 1.")
            .Validate(options => options.DigestMaximumEntries >= 1, $"The setting {section}:DigestMaximumEntries must be at least 1.")
            .Validate(options => options.BatchSize >= 1, $"The setting {section}:BatchSize must be at least 1.")
            .Validate(options => options.ScanInterval > TimeSpan.Zero, $"The setting {section}:ScanInterval must be greater than zero.")
            .Validate(options => options.DeliveryInterval > TimeSpan.Zero, $"The setting {section}:DeliveryInterval must be greater than zero.")
            .Validate(options => IsServerAddress(options.NtfyServer), $"The setting {section}:NtfyServer must be empty or an http or https address without a query.")
            .Validate(options => options.NtfyTopicMinimumLength is >= 1 and <= NtfyTopic.MaximumLength, $"The setting {section}:NtfyTopicMinimumLength must be between 1 and {NtfyTopic.MaximumLength}.")
            .Validate(options => options.EmailConfirmationLifetime > TimeSpan.Zero, $"The setting {section}:EmailConfirmationLifetime must be greater than zero.")
            .Validate(options => options.EmailConfirmationMaximumAttempts >= 1, $"The setting {section}:EmailConfirmationMaximumAttempts must be at least 1.")
            .Validate(options => options.ConfirmationEmailsPerDay >= 1, $"The setting {section}:ConfirmationEmailsPerDay must be at least 1.")
            .Validate(options => options.DigestsPerDay >= 1, $"The setting {section}:DigestsPerDay must be at least 1.")
            .Validate(options => options.MaximumDeliveryAttempts >= 1, $"The setting {section}:MaximumDeliveryAttempts must be at least 1.")
            .Validate(options => options.UsersPerRound >= 1, $"The setting {section}:UsersPerRound must be at least 1.")
            .Validate(options => options.DeliveryParallelism >= 1, $"The setting {section}:DeliveryParallelism must be at least 1.")
            .Validate(options => options.RecordTimeout > TimeSpan.Zero, $"The setting {section}:RecordTimeout must be greater than zero.")
            .ValidateOnStart();
        services.AddScoped<ActivityRecorder>();
        services.AddScoped<ShareEndRecorder>();
        services.AddScoped<ActivityScanner>();
        services.AddScoped<ActivityDigestSender>();
        services.AddScoped<UserDigestDelivery>();
        services.AddScoped<EmailConfirmationService>();
        services.AddSingleton<ActivityDigestWriter>();
        services.AddSingleton<IDigestChannel, ActivityEmailSender>();
        services.AddSingleton<IDigestChannel, ActivityNtfySender>();
        // A redirect would take a digest to an address the administrator never set.
        services.AddHttpClient(ActivityNtfySender.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddHostedService<ActivityWorker>();
        return services;
    }

    public static IEndpointRouteBuilder MapTidholdActivity(this IEndpointRouteBuilder endpoints) => endpoints.MapActivityEndpoints();

    // The topic is appended as a path segment, so the address must not end in a query or a fragment that would swallow it.
    private static bool IsServerAddress(string address) =>
        string.IsNullOrEmpty(address)
        || (Uri.TryCreate(address, UriKind.Absolute, out var uri)
            && (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
            && uri.Query.Length == 0 && uri.Fragment.Length == 0 && uri.UserInfo.Length == 0);
}
