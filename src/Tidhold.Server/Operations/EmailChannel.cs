using Microsoft.Extensions.Options;
using MimeKit;

namespace Tidhold.Server.Operations;

/// <summary>Sends alerts by e-mail through the administrator's mail server (ADR 0023).</summary>
internal sealed class EmailChannel(IMailSubmitter submitter, IOptions<EmailOptions> options) : INotificationChannel
{
    public string Name => "e-mail";

    public bool IsConfigured => submitter.IsConfigured;

    public async Task SendAsync(Alert alert, CancellationToken cancellationToken)
    {
        using var message = new MimeMessage { Subject = alert.Title, Body = new TextPart("plain") { Text = alert.Message } };
        message.From.Add(submitter.Sender);
        message.To.AddRange(options.Value.To.Select(MailboxAddress.Parse));
        await submitter.SendAsync(message, cancellationToken).ConfigureAwait(false);
    }
}
