using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Localization;

namespace Tidhold.Server.Push;

/// <summary>
/// Sends one notice to every device of its account, in the account's language, unless the account is disabled or turned
/// that kind off. Forgets a device the push service no longer knows, or one that failed too many times in a row.
/// </summary>
internal sealed partial class PushDelivery(
    TidholdDbContext database, PushServerKeys keys, PushSender sender, ServerTexts texts, IOptions<PushOptions> options, ILogger<PushDelivery> logger)
{
    public async Task DeliverAsync(PushNotice notice, CancellationToken cancellationToken)
    {
        var user = await database.Users.AsNoTracking()
            .Where(account => account.Id == notice.UserId)
            .Select(account => new { account.IsDisabled, account.MutedPushKinds, account.Language, account.SecurityStamp })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (user is null || user.IsDisabled || (user.MutedPushKinds & notice.Kind) != PushKinds.None)
        {
            return;
        }

        // A device turned on before the account signed out everywhere, or changed its password, is forgotten unsent.
        var stamp = user.SecurityStamp ?? string.Empty;
        await database.PushSubscriptions.Where(device => device.UserId == notice.UserId && device.SecurityStamp != stamp)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
        var devices = await database.PushSubscriptions.Where(device => device.UserId == notice.UserId).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (devices.Count == 0)
        {
            return;
        }

        var language = user.Language ?? ServerTexts.Fallback;
        var payload = PayloadOf(notice with
        {
            Title = texts.Translate(notice.Title, language),
            Body = notice.TranslateBody ? texts.Translate(notice.Body, language) : notice.Body,
        });
        var serverKey = await keys.GetAsync(cancellationToken).ConfigureAwait(false);
        var policy = new PushEndpointPolicy(options.Value.AllowedServiceHosts, options.Value.MaximumEndpointLength);
        foreach (var device in devices)
        {
            var deviceKeys = PushSubscriptionKeys.Parse(device.PublicKey, device.Authentication);

            // The host list may have shrunk since the device subscribed. Such a device is skipped, not deleted, in case it comes back.
            if (deviceKeys is null || !policy.Accepts(device.Endpoint))
            {
                continue;
            }

            var outcome = await sender.SendAsync(device, deviceKeys, payload, serverKey, notice.Tag, cancellationToken).ConfigureAwait(false);
            Record(device, outcome);
        }

        try
        {
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is DbException or DbUpdateException)
        {
            // The notifications went out. Only the failure counts are lost, and the next notice counts again.
            LogNotSaved(exception, notice.UserId);
        }
    }

    /// <summary>The JSON the service worker reads, cut so that it fits in one encrypted record.</summary>
    internal static byte[] PayloadOf(PushNotice notice)
    {
        var body = notice.Body;
        while (true)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["title"] = notice.Title,
                ["body"] = body,
                ["url"] = notice.Url,
                ["tag"] = notice.Tag,
            });
            if (bytes.Length <= PushPayloadEncryptor.MaximumPlaintextLength || body.Length == 0)
            {
                return bytes;
            }

            body = body[..(body.Length / 2)] + "…";
            if (body.Length == 1)
            {
                body = string.Empty;
            }
        }
    }

    private void Record(PushSubscription device, PushOutcome outcome)
    {
        switch (outcome)
        {
            case PushOutcome.Delivered:
                device.Failures = 0;
                break;
            case PushOutcome.Unreachable:
                // Counted, a few hours without Internet would turn the notifications of every device off for good.
                break;
            case PushOutcome.Gone:
                database.PushSubscriptions.Remove(device);
                break;
            default:
                device.Failures++;
                if (device.Failures >= options.Value.MaximumFailures)
                {
                    LogDeviceForgotten(device.UserId, device.Failures);
                    database.PushSubscriptions.Remove(device);
                }

                break;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The failure counts of the devices of account {UserId} could not be saved.")]
    private partial void LogNotSaved(Exception exception, Guid userId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A device of account {UserId} failed {Failures} times in a row and was forgotten.")]
    private partial void LogDeviceForgotten(Guid userId, int failures);
}
