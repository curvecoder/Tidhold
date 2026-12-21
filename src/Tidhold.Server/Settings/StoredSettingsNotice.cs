namespace Tidhold.Server.Settings;

/// <summary>Says in the journal at start that the values changed in the administration are set aside.</summary>
internal sealed partial class StoredSettingsNotice(StoredSettings stored, ILogger<StoredSettingsNotice> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (stored.IgnoresStored)
        {
            LogIgnored(SettingsOptions.SectionName);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Settings changed in the administration are ignored: {Section}:IgnoreStored is true")]
    private partial void LogIgnored(string section);
}
