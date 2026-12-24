using Tidhold.Server.Settings;

namespace Tidhold.Server.Push;

/// <summary>Settings of the notifications sent to phones and browsers by Web Push (section <c>Tidhold:Push</c>, ADR 0055).</summary>
[AppliesAtOnce]
internal sealed class PushOptions
{
    public const string SectionName = "Tidhold:Push";

    /// <summary>Longest preview of a message. With the title and the JSON around it, it stays within one push message.</summary>
    public const int MaximumMessagePreviewLength = 1000;

    /// <summary>Longest life RFC 8292 lets a signature have. Not a choice: push services refuse a longer one.</summary>
    public static readonly TimeSpan MaximumSignatureLifetime = TimeSpan.FromDays(1);

    /// <summary>
    /// Contact the push services may use about this server, <c>mailto:</c> followed by an address or an <c>https</c> address.
    /// Empty turns Web Push off.
    /// </summary>
    public string Subject { get; init; } = string.Empty;

    /// <summary>
    /// Hosts of the push services the server posts to. <c>*.example.com</c> stands for the hosts below example.com. A
    /// subscription whose address is on another host is refused.
    /// </summary>
    public string[] AllowedServiceHosts { get; init; } = ["fcm.googleapis.com", "*.push.services.mozilla.com", "web.push.apple.com", "*.notify.windows.com"];

    /// <summary>Address of an HTTP proxy the push requests go through, such as <c>http://192.168.1.2:3128</c>. Empty connects directly.</summary>
    [ReadAtStart]
    public string Proxy { get; init; } = string.Empty;

    /// <summary>Longest subscription address accepted, in characters.</summary>
    public int MaximumEndpointLength { get; init; } = 2048;

    /// <summary>Devices one account can receive notifications on. Subscribing one more replaces the oldest.</summary>
    public int MaximumDevicesPerUser { get; init; } = 10;

    /// <summary>Longest device name kept, in characters.</summary>
    public int DeviceNameMaximumLength { get; init; } = 100;

    /// <summary>Failed sends in a row after which a device is forgotten.</summary>
    public int MaximumFailures { get; init; } = 5;

    /// <summary>Time a push service keeps a notification for a device that is off. Past it the notification is dropped.</summary>
    public TimeSpan TimeToLive { get; init; } = TimeSpan.FromDays(1);

    /// <summary>Time one request to a push service may take.</summary>
    public TimeSpan SendTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Time a signature of the server stays valid for a push service. RFC 8292 allows at most a day.</summary>
    public TimeSpan SignatureLifetime { get; init; } = TimeSpan.FromHours(12);

    /// <summary>Characters of a message shown in its notification. 0 shows only who wrote.</summary>
    public int MessagePreviewLength { get; init; } = 120;

    /// <summary>Shortest time between two test notifications of one account, so that nobody can flood the push services.</summary>
    public TimeSpan TestInterval { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Notifications waiting to be sent. Past it new ones are dropped, never the change they tell about.</summary>
    [ReadAtStart]
    public int QueueSize { get; init; } = 1000;

    /// <summary>Notifications sent at the same time.</summary>
    [ReadAtStart]
    public int Parallelism { get; init; } = 4;
}
