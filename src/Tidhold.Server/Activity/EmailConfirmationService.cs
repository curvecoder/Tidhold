using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MimeKit;
using Tidhold.Server.Data;
using Tidhold.Server.Localization;
using Tidhold.Server.Operations;

namespace Tidhold.Server.Activity;

/// <summary>What became of a request for a confirmation code.</summary>
internal enum ConfirmationMailOutcome
{
    Sent,

    /// <summary>The account had all its confirmation e-mails of the day sent already.</summary>
    LimitReached,

    /// <summary>The mail server refused the message or did not answer.</summary>
    NotSent,
}

/// <summary>What became of a code the user typed.</summary>
internal enum ConfirmationOutcome
{
    Confirmed,
    NothingPending,

    /// <summary>The code expired, or too many wrong ones were tried: only a new code can confirm the address.</summary>
    Unusable,
    Wrong,
}

/// <summary>
/// Confirms that an account owns the address its digests are to go to, with a code mailed to that address (ADR 0034).
/// Until then the server mails nothing else there, so an account cannot turn the digests on a stranger's mailbox.
/// </summary>
internal sealed partial class EmailConfirmationService(
    TidholdDbContext database,
    IMailSubmitter mail,
    ServerTexts texts,
    IOptions<ActivityOptions> options,
    IOptions<NotificationOptions> notifications,
    TimeProvider clock,
    ILogger<EmailConfirmationService> logger)
{
    /// <summary>Upper bound of the six-digit codes.</summary>
    private const int CodeRange = 1_000_000;

    /// <summary>Longest text read as a code: anything longer is wrong without being hashed.</summary>
    private const int CodeInputMaximumLength = 16;

    /// <summary>Mails a new code to <paramref name="address"/>, which replaces any address waiting before it.</summary>
    public async Task<ConfirmationMailOutcome> RequestAsync(TidholdUser user, EmailAddress address, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow();

        // Counted by the database, and before the send. Requests sent together would otherwise all read the same count, and a
        // mail server that fails must not let the same account ask again without limit.
        var today = ActivityChannelStateQueries.DayOf(now);
        await database.TodayAsync(user.Id, ActivityEmailSender.ChannelName, today, cancellationToken).ConfigureAwait(false);
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var counted = await database.ActivityChannelStates
            .Where(state => state.UserId == user.Id && state.Channel == ActivityEmailSender.ChannelName && state.Day == today && state.ConfirmationsSent < settings.ConfirmationEmailsPerDay)
            .ExecuteUpdateAsync(setters => setters.SetProperty(state => state.ConfirmationsSent, state => state.ConfirmationsSent + 1), cancellationToken)
            .ConfigureAwait(false);
        if (counted == 0)
        {
            return ConfirmationMailOutcome.LimitReached;
        }

        var code = RandomNumberGenerator.GetInt32(CodeRange).ToString("D6", CultureInfo.InvariantCulture);
        var pending = await database.EmailConfirmations.FindAsync([user.Id], cancellationToken).ConfigureAwait(false);
        if (pending is null)
        {
            pending = new EmailConfirmation { UserId = user.Id };
            database.EmailConfirmations.Add(pending);
        }

        pending.Address = address.Value;
        pending.CodeHash = HashOf(user.Id, code);
        pending.ExpiresAt = now + settings.EmailConfirmationLifetime;
        pending.Attempts = 0;
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await TrySendAsync(user, address, code, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Makes the waiting address the one digests go to when <paramref name="code"/> is the one mailed to it.</summary>
    public async Task<ConfirmationOutcome> ConfirmAsync(TidholdUser user, string? code, CancellationToken cancellationToken)
    {
        var pending = await database.EmailConfirmations.FindAsync([user.Id], cancellationToken).ConfigureAwait(false);
        if (pending is null)
        {
            return ConfirmationOutcome.NothingPending;
        }

        // Counted by the database before the code is compared: guesses sent together would otherwise all read the same count.
        var maximum = options.Value.EmailConfirmationMaximumAttempts;
        var counted = await database.EmailConfirmations
            .Where(confirmation => confirmation.UserId == user.Id && confirmation.Attempts < maximum)
            .ExecuteUpdateAsync(setters => setters.SetProperty(confirmation => confirmation.Attempts, confirmation => confirmation.Attempts + 1), cancellationToken)
            .ConfigureAwait(false);
        if (counted == 0 || pending.ExpiresAt <= clock.GetUtcNow())
        {
            return ConfirmationOutcome.Unusable;
        }

        if (!Matches(pending.CodeHash, user.Id, code))
        {
            return ConfirmationOutcome.Wrong;
        }

        user.NotificationEmail = pending.Address;
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await CancelAsync(user.Id, cancellationToken).ConfigureAwait(false);
        return ConfirmationOutcome.Confirmed;
    }

    /// <summary>Forgets the address waiting for confirmation, if any.</summary>
    public Task CancelAsync(Guid userId, CancellationToken cancellationToken) =>
        database.EmailConfirmations.Where(confirmation => confirmation.UserId == userId).ExecuteDeleteAsync(cancellationToken);

    /// <summary>The address waiting for confirmation, or null.</summary>
    public Task<string?> PendingAddressAsync(Guid userId, CancellationToken cancellationToken) =>
        database.EmailConfirmations.AsNoTracking()
            .Where(confirmation => confirmation.UserId == userId)
            .Select(confirmation => confirmation.Address)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<ConfirmationMailOutcome> TrySendAsync(TidholdUser user, EmailAddress address, string code, CancellationToken cancellationToken)
    {
        var tag = user.Language ?? ServerTexts.Fallback;
        using var message = new MimeMessage
        {
            Subject = texts.Translate("Confirm your e-mail address for Tidhold", tag),
            Body = new TextPart("plain")
            {
                Text = texts.Translate($"Your Tidhold confirmation code is {code}. Enter it in the Notifications section of your account. If you did not ask for it, ignore this message.", tag),
            },
        };
        message.From.Add(mail.Sender);
        message.To.Add(MailboxAddress.Parse(address.Value));
        using var expiry = new CancellationTokenSource(notifications.Value.SendTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, expiry.Token);
        try
        {
            await mail.SendAsync(message, linked.Token).ConfigureAwait(false);
            return ConfirmationMailOutcome.Sent;
        }
        catch (NotificationException exception)
        {
            LogNotSent(user.Id, exception.Message);
            return ConfirmationMailOutcome.NotSent;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Only the send time limit ended it: the user is told to try again, the request itself was not cancelled.
            LogNotSent(user.Id, "The mail server did not answer in time.");
            return ConfirmationMailOutcome.NotSent;
        }
    }

    private static string HashOf(Guid userId, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{userId:N}:{code}"))));

    private static bool Matches(string expectedHash, Guid userId, string? code) =>
        code is { Length: > 0 and <= CodeInputMaximumLength }
        && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(HashOf(userId, code.Trim())), Encoding.ASCII.GetBytes(expectedHash));

    [LoggerMessage(Level = LogLevel.Warning, Message = "The confirmation code of account {UserId} could not be e-mailed: {Error}")]
    private partial void LogNotSent(Guid userId, string error);
}
