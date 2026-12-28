using System.Net;
using System.Net.Sockets;
using AwesomeAssertions;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using Tidhold.Server.Operations;

namespace Tidhold.Server.Tests;

/// <summary>A mail server that lacks what the settings ask for is a failed channel, never a stop of the server.</summary>
public sealed class SmtpSubmitterTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(SecureSocketOptions.StartTls, "")]
    [InlineData(SecureSocketOptions.None, "ana")]
    public async Task SendAsync_WhenTheServerLacksWhatIsAsked_ReportsAFailedChannel(SecureSocketOptions security, string userName)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var server = AnswerOnceAsync(listener);
        var options = new EmailOptions
        {
            Host = "127.0.0.1",
            Port = ((IPEndPoint)listener.LocalEndpoint).Port,
            Security = security,
            UserName = userName,
            Password = "test-only",
        };
        var message = new MimeMessage { Subject = "Test", Body = new TextPart("plain") { Text = "Test" } };

        var send = () => new SmtpSubmitter(Options.Create(options)).SendAsync(message, Token);

        await send.Should().ThrowAsync<NotificationException>();
        await server;
    }

    // Offers no extension at all: neither STARTTLS nor AUTH.
    private static async Task AnswerOnceAsync(TcpListener listener)
    {
        using var client = await listener.AcceptTcpClientAsync(Token);
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream);
        await using var writer = new StreamWriter(stream) { AutoFlush = true, NewLine = "\r\n" };
        await writer.WriteLineAsync("220 test ready");
        try
        {
            while (await reader.ReadLineAsync(Token) is { } line)
            {
                await writer.WriteLineAsync(line.StartsWith("QUIT", StringComparison.OrdinalIgnoreCase) ? "221 bye" : "250 test");
            }
        }
        catch (IOException)
        {
            // The client closes the connection without a word once it gives up, which is what this test expects.
        }
    }
}
