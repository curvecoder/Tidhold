using MimeKit;

namespace Tidhold.Server.Operations;

/// <summary>Hands a message to the mail server of <c>Tidhold:Notifications:Email</c>: the alerts, the users' digests and their confirmation codes go through it.</summary>
internal interface IMailSubmitter
{
    /// <summary>Whether a mail server is set.</summary>
    bool IsConfigured { get; }

    /// <summary>Sender address set for the server.</summary>
    MailboxAddress Sender { get; }

    /// <summary>Sends the message. A refusal or an unreachable server throws <see cref="NotificationException"/>.</summary>
    Task SendAsync(MimeMessage message, CancellationToken cancellationToken);
}
