using MimeKit;
using Tidhold.Server.Data;
using Tidhold.Server.Operations;

namespace Tidhold.Server.Activity;

/// <summary>E-mails digests through the mail server the administrator set for the alerts (ADR 0034).</summary>
internal sealed class ActivityEmailSender(IMailSubmitter submitter) : IDigestChannel
{
    public const string ChannelName = "e-mail";

    public string Name => ChannelName;

    public bool IsAvailable => submitter.IsConfigured;

    public string? AddressOf(TidholdUser user) => user.NotificationEmail;

    public async Task SendAsync(string address, ActivityDigest digest, CancellationToken cancellationToken)
    {
        var recipient = EmailAddress.Parse(address) ?? throw new NotificationException("The e-mail address of this account is not valid.");
        using var message = new MimeMessage { Subject = digest.Title, Body = new TextPart("plain") { Text = digest.Body } };
        message.From.Add(submitter.Sender);
        message.To.Add(MailboxAddress.Parse(recipient.Value));
        await submitter.SendAsync(message, cancellationToken).ConfigureAwait(false);
    }
}
