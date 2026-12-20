using System.Net;
using AwesomeAssertions;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl.Tests;

/// <summary>The checks run after each switch (ADR 0012).</summary>
public sealed class HttpServerProbeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Check_WhenTheServerBecomesReadyAndWorks_ReportsNoProblem()
    {
        var server = new ScriptedHandler { NotReadyAnswers = 2 };

        var problems = await Probe(server).CheckAsync(Token);

        problems.Should().BeEmpty();
        server.Requests.Count(path => string.Equals(path, "/health/ready", StringComparison.Ordinal)).Should().Be(3);
        server.Requests.Should().Contain(["/", "/api/account/security"]).And.Contain(path => path.StartsWith("/s/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Check_WhenTheServerNeverGetsReady_ReportsTheWaitAndSkipsTheSmokeChecks()
    {
        var server = new ScriptedHandler { NotReadyAnswers = int.MaxValue };

        var problems = await Probe(server).CheckAsync(Token);

        problems.Should().ContainSingle().Which.Should().Contain("http://127.0.0.1:5000/health/ready");
        server.Requests.Should().OnlyContain(path => string.Equals(path, "/health/ready", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Check_WhenTheApiAnswersWithoutSignIn_ReportsIt()
    {
        var server = new ScriptedHandler { Overrides = { ["/api/account/security"] = HttpStatusCode.OK } };

        var problems = await Probe(server).CheckAsync(Token);

        problems.Should().ContainSingle().Which.Should().Contain("/api/account/security").And.Contain("401");
    }

    [Fact]
    public async Task Check_WhenTheServerIsDown_ReportsTheWait()
    {
        var server = new ScriptedHandler { Down = true };

        var problems = await Probe(server).CheckAsync(Token);

        problems.Should().ContainSingle().Which.Should().Contain("/health/ready");
    }

    private static HttpServerProbe Probe(ScriptedHandler server)
    {
        var options = Options.Create(new ReleasesOptions
        {
            ServerAddress = "http://127.0.0.1:5000",
            ReadyTimeout = TimeSpan.FromMilliseconds(300),
            ReadyPollInterval = TimeSpan.FromMilliseconds(10),
        });
        return new HttpServerProbe(new HttpClient(server) { BaseAddress = new Uri(options.Value.ServerAddress) }, options, TimeProvider.System);
    }

    /// <summary>Answers like a working server, unless told otherwise.</summary>
    private sealed class ScriptedHandler : HttpMessageHandler
    {
        public int NotReadyAnswers { get; init; }

        public bool Down { get; init; }

        public Dictionary<string, HttpStatusCode> Overrides { get; } = new(StringComparer.Ordinal);

        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            Requests.Add(path);
            if (Down)
            {
                throw new HttpRequestException("Connection refused");
            }

            var status = path switch
            {
                _ when Overrides.TryGetValue(path, out var forced) => forced,
                "/health/ready" => Requests.Count(seen => string.Equals(seen, path, StringComparison.Ordinal)) > NotReadyAnswers ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable,
                "/" => HttpStatusCode.OK,
                "/api/account/security" => HttpStatusCode.Unauthorized,
                _ => HttpStatusCode.NotFound,
            };
            var page = string.Equals(path, "/", StringComparison.Ordinal);
            var response = new HttpResponseMessage(status) { Content = new StringContent(page ? "<!doctype html>" : string.Empty) };
            if (page)
            {
                response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/html");
            }

            return Task.FromResult(response);
        }
    }
}
