using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Operations;

namespace Tidhold.Server.Tests;

public sealed class WebhookChannelTests
{
    private const string Address = "https://hooks.example.org/api/webhook/tidhold-7c1e2f9a?token=query-secret";
    private const string Secret = "shared-signing-secret";
    private static readonly Alert DatabaseAlert = new("health:database", "Tidhold: database is Unhealthy", "The database cannot be opened.", AlertSeverity.Critical);

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 22, 10, 30, 0, TimeSpan.Zero));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SendAsync_WhenTheAlertIsSent_PostsItsFieldsAsJson()
    {
        var handler = new ScriptedHandler(HttpStatusCode.OK);
        var channel = Channel(handler, new WebhookOptions { Url = Address, ServerName = "nas-salon" });

        await channel.SendAsync(DatabaseAlert, Token);

        var request = handler.Requests.Should().ContainSingle().Which;
        request.Method.Should().Be(HttpMethod.Post.Method);
        request.ContentType.Should().Be("application/json; charset=utf-8");
        using var json = JsonDocument.Parse(request.Body);
        var root = json.RootElement;
        root.GetProperty("kind").GetString().Should().Be("health");
        root.GetProperty("key").GetString().Should().Be("health:database");
        root.GetProperty("severity").GetString().Should().Be("critical");
        root.GetProperty("title").GetString().Should().Be(DatabaseAlert.Title);
        root.GetProperty("message").GetString().Should().Be(DatabaseAlert.Message);
        root.GetProperty("time").GetString().Should().Be("2026-12-22T10:30:00Z");
        root.GetProperty("server").GetString().Should().Be("nas-salon");
    }

    [Fact]
    public async Task SendAsync_WhenNoServerNameIsSet_SendsTheMachineName()
    {
        var handler = new ScriptedHandler(HttpStatusCode.OK);
        var channel = Channel(handler, new WebhookOptions { Url = Address });

        await channel.SendAsync(DatabaseAlert, Token);

        using var json = JsonDocument.Parse(handler.Requests.Should().ContainSingle().Which.Body);
        json.RootElement.GetProperty("server").GetString().Should().Be(Environment.MachineName);
    }

    [Fact]
    public async Task SendAsync_WhenASigningSecretIsSet_SignsTheExactBytesSent()
    {
        var handler = new ScriptedHandler(HttpStatusCode.OK);
        var channel = Channel(handler, new WebhookOptions { Url = Address, SigningSecret = Secret });

        await channel.SendAsync(DatabaseAlert, Token);

        var request = handler.Requests.Should().ContainSingle().Which;
        var expected = "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), request.Body));
        request.Signature.Should().Be(expected);
    }

    [Fact]
    public async Task SendAsync_WhenNoSigningSecretIsSet_SendsNoSignature()
    {
        var handler = new ScriptedHandler(HttpStatusCode.OK);
        var channel = Channel(handler, new WebhookOptions { Url = Address });

        await channel.SendAsync(DatabaseAlert, Token);

        handler.Requests.Should().ContainSingle().Which.Signature.Should().BeNull();
    }

    [Fact]
    public async Task SendAsync_WhenTheReceiverAnswers503ThenOk_DeliversOnTheSecondAttempt()
    {
        var handler = new ScriptedHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        var channel = Channel(handler, new WebhookOptions { Url = Address, RetryDelay = TimeSpan.Zero });

        await channel.SendAsync(DatabaseAlert, Token);

        handler.Requests.Should().HaveCount(2);
        handler.Requests[1].Body.Should().Equal(handler.Requests[0].Body);
    }

    [Fact]
    public async Task SendAsync_WhenTheReceiverAnswers400_FailsWithoutRetrying()
    {
        var handler = new ScriptedHandler(HttpStatusCode.BadRequest, HttpStatusCode.OK);
        var channel = Channel(handler, new WebhookOptions { Url = Address, RetryDelay = TimeSpan.Zero });

        var send = () => channel.SendAsync(DatabaseAlert, Token);

        (await send.Should().ThrowAsync<NotificationException>()).Which.Message.Should().Contain("400");
        handler.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task SendAsync_WhenEveryAttemptFails_GivesUpAfterAttemptsWithoutTheAddressSecrets()
    {
        var handler = new ScriptedHandler(HttpStatusCode.BadGateway, HttpStatusCode.BadGateway, HttpStatusCode.BadGateway, HttpStatusCode.OK);
        var channel = Channel(handler, new WebhookOptions { Url = Address, SigningSecret = Secret, Attempts = 3, RetryDelay = TimeSpan.Zero });

        var send = () => channel.SendAsync(DatabaseAlert, Token);

        var message = (await send.Should().ThrowAsync<NotificationException>()).Which.Message;
        handler.Requests.Should().HaveCount(3);
        message.Should().Contain("502").And.Contain("hooks.example.org");
        message.Should().NotContain("tidhold-7c1e2f9a").And.NotContain("query-secret").And.NotContain(Secret);
    }

    [Fact]
    public async Task SendAsync_WhenTheReceiverRedirects_FailsWithoutFollowingTheRedirect()
    {
        var handler = new ScriptedHandler(HttpStatusCode.Found, HttpStatusCode.OK);
        var channel = Channel(handler, new WebhookOptions { Url = Address, RetryDelay = TimeSpan.Zero });

        var send = () => channel.SendAsync(DatabaseAlert, Token);

        (await send.Should().ThrowAsync<NotificationException>()).Which.Message.Should().Contain("302");
        handler.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task SendAsync_WhenAnAttemptGetsNoAnswerInTime_TriesAgain()
    {
        var handler = new ScriptedHandler(HttpStatusCode.OK) { HangFirstAttempt = true };
        var channel = Channel(handler, new WebhookOptions { Url = Address, AttemptTimeout = TimeSpan.FromSeconds(10), RetryDelay = TimeSpan.Zero });

        var send = channel.SendAsync(DatabaseAlert, Token);
        var first = await Task.WhenAny(handler.FirstAttemptStarted, send);
        first.Should().BeSameAs(handler.FirstAttemptStarted, "the first attempt waits for an answer that never comes");
        _clock.Advance(TimeSpan.FromSeconds(10));
        await send;

        handler.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task SendAsync_WhenTheCallerCancels_ThrowsTheCancellation()
    {
        var handler = new ScriptedHandler(HttpStatusCode.OK);
        var channel = Channel(handler, new WebhookOptions { Url = Address });
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var send = () => channel.SendAsync(DatabaseAlert, cancelled.Token);

        await send.Should().ThrowAsync<OperationCanceledException>();
    }

    [Theory]
    [InlineData("", false)]
    [InlineData(Address, true)]
    public void IsConfigured_WhenTheUrlIsSetOrNot_SaysSo(string url, bool configured)
    {
        var channel = Channel(new ScriptedHandler(HttpStatusCode.OK), new WebhookOptions { Url = url });

        channel.IsConfigured.Should().Be(configured);
    }

    [Fact]
    public void CreateHandler_WhenTheWebhookClientIsBuilt_DoesNotFollowRedirects()
    {
        var services = new ServiceCollection().AddLogging().AddSingleton(TimeProvider.System);
        services.AddTidholdOperations(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        HttpMessageHandler handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(WebhookChannel.HttpClientName);
        while (handler is DelegatingHandler delegating && delegating.InnerHandler is { } inner)
        {
            handler = inner;
        }

        handler.Should().BeOfType<SocketsHttpHandler>().Which.AllowAutoRedirect.Should().BeFalse();
    }

    private WebhookChannel Channel(HttpMessageHandler handler, WebhookOptions settings) =>
        new(new SingleClientFactory(handler), Options.Create(settings), _clock);

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    /// <summary>What a request carried, read before the channel disposes it.</summary>
    private sealed record ReceivedRequest(string Method, string? ContentType, byte[] Body, string? Signature);

    /// <summary>Answers each request with the next scripted status, and can leave the first one without an answer.</summary>
    private sealed class ScriptedHandler(params HttpStatusCode[] statuses) : HttpMessageHandler
    {
        private readonly TaskCompletionSource _firstAttemptStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<ReceivedRequest> Requests { get; } = [];

        public bool HangFirstAttempt { get; init; }

        public Task FirstAttemptStarted => _firstAttemptStarted.Task;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            var signature = request.Headers.TryGetValues("X-Tidhold-Signature", out var values) ? values.Single() : null;
            Requests.Add(new ReceivedRequest(request.Method.Method, request.Content?.Headers.ContentType?.ToString(), body, signature));
            if (HangFirstAttempt && Requests.Count == 1)
            {
                _firstAttemptStarted.SetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            var status = HangFirstAttempt ? statuses[Requests.Count - 2] : statuses[Requests.Count - 1];
            var response = new HttpResponseMessage(status);
            if (status == HttpStatusCode.Found)
            {
                response.Headers.Location = new Uri("https://elsewhere.example.net/collect");
            }

            return response;
        }
    }
}
