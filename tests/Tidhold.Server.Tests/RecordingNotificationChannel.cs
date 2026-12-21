using Tidhold.Server.Operations;

namespace Tidhold.Server.Tests;

/// <summary>A notification channel that keeps what it was sent, or refuses everything.</summary>
internal sealed class RecordingNotificationChannel(string name, bool configured = true, bool fails = false) : INotificationChannel
{
    public List<Alert> Sent { get; } = [];

    public int Attempts { get; private set; }

    public string Name => name;

    public bool IsConfigured => configured;

    public Task SendAsync(Alert alert, CancellationToken cancellationToken)
    {
        Attempts++;
        if (fails)
        {
            throw new NotificationException("Refused by the test channel.");
        }

        Sent.Add(alert);
        return Task.CompletedTask;
    }
}
