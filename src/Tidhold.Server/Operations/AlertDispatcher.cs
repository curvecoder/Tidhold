using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using Tidhold.Server.Localization;

namespace Tidhold.Server.Operations;

/// <summary>
/// Sends alerts to every configured channel (ADR 0023). The same problem is sent again only after
/// <see cref="NotificationOptions.RepeatInterval"/>, or once it ended and came back, so a full disk does not send a message
/// at every check.
/// </summary>
internal sealed partial class AlertDispatcher(
    IEnumerable<INotificationChannel> channels,
    IOptions<NotificationOptions> options,
    ServerTexts texts,
    TimeProvider clock,
    ILogger<AlertDispatcher> logger)
{
    private readonly INotificationChannel[] _channels = [.. channels];
    private readonly ConcurrentDictionary<string, DateTimeOffset> _sent = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (Alert Alert, DateTimeOffset Since)> _pending = new(StringComparer.Ordinal);

    /// <summary>Names of the channels whose settings are filled in.</summary>
    public IReadOnlyList<string> ConfiguredChannels() => [.. _channels.Where(channel => channel.IsConfigured).Select(channel => channel.Name)];

    public async Task RaiseAsync(Alert alert, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        _pending.AddOrUpdate(alert.Key, (alert, now), (_, pending) => (alert, pending.Since));
        if (_sent.TryGetValue(alert.Key, out var last) && now - last < options.Value.RepeatInterval)
        {
            return;
        }

        // Logged as well, so the journal keeps the alert when no channel is set or when one fails.
        LogRaised(alert.Title, alert.Message);
        var results = await SendToAllAsync(alert, cancellationToken).ConfigureAwait(false);
        foreach (var failed in results.Where(result => result.Error is not null))
        {
            LogSendFailed(failed.Channel, failed.Error);
        }

        // Only an alert someone received waits for the repeat interval. One every channel refused is tried again at the next check.
        if (results.Count == 0 || results.Any(result => result.Error is null))
        {
            _sent[alert.Key] = now;
        }
    }

    /// <summary>Forgets that the alert was sent, once its problem ended, so it is sent at once if it comes back.</summary>
    public void Clear(string key)
    {
        _sent.TryRemove(key, out _);
        _pending.TryRemove(key, out _);
    }

    /// <summary>The alerts raised whose problem has not ended, oldest first, in the language of the alerts.</summary>
    public IReadOnlyList<PendingAlert> Pending()
    {
        var language = options.Value.Language;
        return [.. _pending.Values
            .OrderBy(pending => pending.Since)
            .Select(pending => new PendingAlert(pending.Alert.Key, texts.Translate(pending.Alert.Title, language), AlertSeverityNames.NameOf(pending.Alert.Severity), pending.Since))];
    }

    /// <summary>Sends a test message on every configured channel, whatever was sent before, and reports each one.</summary>
    public Task<IReadOnlyList<ChannelResult>> SendTestAsync(CancellationToken cancellationToken) =>
        SendToAllAsync(new Alert("test", "Tidhold test notification", "This message checks that Tidhold can reach you.", AlertSeverity.Info), cancellationToken);

    private async Task<IReadOnlyList<ChannelResult>> SendToAllAsync(Alert english, CancellationToken cancellationToken)
    {
        var language = options.Value.Language;
        var alert = english with { Title = texts.Translate(english.Title, language), Message = texts.Translate(english.Message, language) };
        var results = new List<ChannelResult>();
        foreach (var channel in _channels.Where(channel => channel.IsConfigured))
        {
            results.Add(await SendAsync(channel, alert, cancellationToken).ConfigureAwait(false));
        }

        return results;
    }

    private async Task<ChannelResult> SendAsync(INotificationChannel channel, Alert alert, CancellationToken cancellationToken)
    {
        var timeout = options.Value.SendTimeout;
        using var expiry = new CancellationTokenSource(timeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, expiry.Token);
        try
        {
            await channel.SendAsync(alert, linked.Token).ConfigureAwait(false);
            return new ChannelResult(channel.Name, Error: null);
        }
        catch (NotificationException exception)
        {
            return new ChannelResult(channel.Name, exception.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Only the send time limit ended it: the channel is reported as failing, the caller goes on.
            return new ChannelResult(channel.Name, $"No answer within {timeout}.");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Alert: {Title}. {Message}")]
    private partial void LogRaised(string title, string message);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The alert could not be sent by {Channel}: {Error}")]
    private partial void LogSendFailed(string channel, string? error);
}
