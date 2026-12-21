using System.Net.Sockets;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Tidhold.Server.Operations;

/// <summary>Sends alerts by e-mail through the administrator's mail server (ADR 0023).</summary>
internal sealed class EmailChannel(IOptions<EmailOptions> options) : INotificationChannel
{
    public string Name => "e-mail";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.Host);

    public async Task SendAsync(Alert alert, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var message = Compose(alert, settings);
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
            throw new NotificationException($"The mail server {settings.Host}:{settings.Port} refused the alert or cannot be reached: {exception.Message}", exception);
        }
    }

    private static MimeMessage Compose(Alert alert, EmailOptions settings)
    {
        var message = new MimeMessage { Subject = alert.Title, Body = new TextPart("plain") { Text = alert.Message } };
        message.From.Add(MailboxAddress.Parse(settings.From));
        message.To.AddRange(settings.To.Select(MailboxAddress.Parse));
        return message;
    }
}
