using System.Net;
using AwesomeAssertions;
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

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
