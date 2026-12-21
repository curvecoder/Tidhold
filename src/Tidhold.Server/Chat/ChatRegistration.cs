using Microsoft.Extensions.Options;
using Tidhold.Server.Hosting;

namespace Tidhold.Server.Chat;

internal static class ChatRegistration
{
    /// <summary>Name of the module in the sign-in state.</summary>
    public const string ModuleName = "chat";

    // \uXXXX is the longest form of one character in JSON. The rest of the body is a field name and braces.
    private const int JsonBytesPerCharacter = 6;
    private const int RequestOverheadBytes = 1024;

    public static IServiceCollection AddTidholdChat(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = ChatOptions.SectionName;
        services.AddOptions<ChatOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => options.MessageMaximumLength is >= 1 and <= ChatLimits.StoredTextMaximumLength, $"The setting {section}:MessageMaximumLength must be between 1 and {ChatLimits.StoredTextMaximumLength}.")
            .Validate(options => options.TitleMaximumLength is >= 1 and <= ChatLimits.TitleMaximumLength, $"The setting {section}:TitleMaximumLength must be between 1 and {ChatLimits.TitleMaximumLength}.")
            .Validate(options => options.MaximumMembers >= 2, $"The setting {section}:MaximumMembers must be at least 2.")
            .Validate(options => options.PageSize >= 1, $"The setting {section}:PageSize must be at least 1.")
            .Validate(options => options.StreamLifetime > TimeSpan.Zero, $"The setting {section}:StreamLifetime must be greater than zero.")
            .Validate(options => options.KeepAliveInterval > TimeSpan.Zero, $"The setting {section}:KeepAliveInterval must be greater than zero.")
            .Validate(options => options.MaximumStreamsPerUser >= 1, $"The setting {section}:MaximumStreamsPerUser must be at least 1.")
            .Validate(options => options.MaximumListedConversations >= 1, $"The setting {section}:MaximumListedConversations must be at least 1.")
            .Validate(
                options => options.RequestBodyLimit >= (options.MessageMaximumLength * JsonBytesPerCharacter) + RequestOverheadBytes,
                $"The setting {section}:RequestBodyLimit must hold MessageMaximumLength six times over plus {RequestOverheadBytes} bytes.")
            .Validate(options => options.StreamBufferSize >= 1, $"The setting {section}:StreamBufferSize must be at least 1.")
            .Validate(
                options => options.RetentionDays is >= 0 and <= ChatOptions.MaximumRetentionDays,
                $"The setting {section}:RetentionDays must be between 0 and {ChatOptions.MaximumRetentionDays}, and 0 keeps every message.")
            .Validate(options => options.RetentionBatchSize is >= 1 and <= 100000, $"The setting {section}:RetentionBatchSize must be between 1 and 100000.")
            .Validate(
                options => options.RetentionInterval >= ChatOptions.MinimumRetentionInterval,
                $"The setting {section}:RetentionInterval must be at least {ChatOptions.MinimumRetentionInterval}.")
            .Validate(options => Enum.IsDefined(options.Directory), $"The setting {section}:Directory must be Everyone or SharedGroups.")
            .Validate(options => options.MaximumListedPeople >= 1, $"The setting {section}:MaximumListedPeople must be at least 1.")
            .Validate(options => options.PresenceOnlineWindow > TimeSpan.Zero, $"The setting {section}:PresenceOnlineWindow must be greater than zero.")
            .Validate(options => options.PresenceAwayWindow > options.PresenceOnlineWindow, $"The setting {section}:PresenceAwayWindow must be longer than PresenceOnlineWindow.")
            .Validate(
                options => options.PresenceHeartbeatInterval > TimeSpan.Zero && options.PresenceHeartbeatInterval < options.PresenceOnlineWindow,
                $"The setting {section}:PresenceHeartbeatInterval must be greater than zero and shorter than PresenceOnlineWindow.")
            .ValidateOnStart();
        services.AddSingleton<ChatEvents>();
        services.AddSingleton<ChatSessionCheck>();
        services.AddSingleton<ChatPresence>();
        services.AddScoped<ChatService>();
        services.AddScoped<ChatDirectory>();
        services.AddScoped<ChatMessageWriter>();
        services.AddScoped<ChatMembershipService>();
        services.AddScoped<ChatRetention>();
        services.AddHostedService<ChatRetentionWorker>();
        return services;
    }

    /// <summary>Maps the routes when the module is switched on. Switched off, it exposes nothing (ADR 0002).</summary>
    public static IEndpointRouteBuilder MapTidholdChat(this IEndpointRouteBuilder endpoints)
    {
        if (!endpoints.ServiceProvider.GetRequiredService<IOptions<ChatOptions>>().Value.Enabled)
        {
            return endpoints;
        }

        endpoints.ServiceProvider.GetRequiredService<EnabledModules>().Add(ModuleName);
        return endpoints.MapChatEndpoints();
    }
}
