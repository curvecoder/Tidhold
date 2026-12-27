using System.Net;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tidhold.Server.Operations;

namespace Tidhold.Server.Tests;

public sealed class NtfyChannelTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SendAsync_WhenTheTitleHasLineBreaksAndAccents_SendsAOneLineAsciiTitle()
    {
        var handler = new RecordingHandler();
        var channel = new NtfyChannel(new SingleClientFactory(handler), Options.Create(new NtfyOptions { Url = "https://ntfy.example.org/t" }));

        await channel.SendAsync(new Alert("health:usb", "Disque débranché\r\nX-Injected: yes", "USB disk cannot be reached."), Token);

        var title = handler.Request.Should().BeOfType<HttpRequestMessage>().Which.Headers.GetValues("Title").Should().ContainSingle().Which;
        title.Should().NotContain("\r").And.NotContain("\n").And.MatchRegex("^[ -~]+$");
        title.Should().StartWith("Disque d");
    }

    [Fact]
    public async Task SendAsync_WhenTheServerAnswersWithALongBody_DoesNotReadIt()
    {
        var handler = new RecordingHandler(new UnreadableContent());
        var channel = new NtfyChannel(new SingleClientFactory(handler), Options.Create(new NtfyOptions { Url = "https://ntfy.example.org/t" }));

        // The answer is judged by its status: its body could fill the memory.
        await channel.SendAsync(new Alert("health:usb", "Disk", "Unplugged."), Token);

        handler.Request.Should().NotBeNull();
    }

    [Fact]
    public void Client_WhenAServerAnswersWithARedirect_DoesNotFollowIt()
    {
        using var factory = new TidholdServerFactory();
        var handler = factory.Services.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(NtfyChannel.HttpClientName);
        while (handler is DelegatingHandler { InnerHandler: { } inner })
        {
            handler = inner;
        }

        handler.Should().BeOfType<SocketsHttpHandler>().Which.AllowAutoRedirect.Should().BeFalse("it would hand the access token to another address");
    }

    [Theory]
    [InlineData("Auto")]
    [InlineData("StartTlsWhenAvailable")]
    [InlineData("None")]
    public void EmailSecurity_WhenItMaySendThePasswordInClear_StopsTheStart(string security)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Notifications:Email:Host"] = "mail.example.org",
            ["Tidhold:Notifications:Email:From"] = "tidhold@example.org",
            ["Tidhold:Notifications:Email:To:0"] = "ana@example.org",
            ["Tidhold:Notifications:Email:Password"] = "a password",
            ["Tidhold:Notifications:Email:Security"] = security,
        });

        var start = () => factory.Services;

        start.Should().Throw<OptionsValidationException>().WithMessage("*Tidhold:Notifications:Email:Security*");
    }

    private sealed class UnreadableContent : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => throw new IOException("The body was read.");

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class RecordingHandler(HttpContent? answer = null) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = answer });
        }
    }
}
