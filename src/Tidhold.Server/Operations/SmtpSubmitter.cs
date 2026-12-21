using System.Net.Sockets;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Tidhold.Server.Operations;

/// <summary>Submits messages over SMTP with MailKit.</summary>
internal sealed class SmtpSubmitter(IOptions<EmailOptions> options) : IMailSubmitter
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.Host);

    public MailboxAddress Sender => MailboxAddress.Parse(options.Value.From);

    public async Task SendAsync(MimeMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var client = new SmtpClient();
        try
        {
            await client.ConnectAsync(settings.Host, settings.Port, settings.Security, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(settings.UserName))
            {
                await client.AuthenticateAsync(settings.UserName, settings.Password, cancellationToken).ConfigureAwait(false);
            }

            await client.SendAsync(message, cancellationToken).ConfigureAwait(false);
            await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is SocketException or IOException or SslHandshakeException or AuthenticationException
            or CommandException or ProtocolException or ServiceNotConnectedException or ServiceNotAuthenticatedException)
        {
            throw new NotificationException($"The mail server {settings.Host}:{settings.Port} refused the message or cannot be reached: {exception.Message}", exception);
        }
    }
}
