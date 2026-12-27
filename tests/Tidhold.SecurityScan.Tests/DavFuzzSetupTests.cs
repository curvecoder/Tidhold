using System.Net;
using System.Text;
using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Tidhold.SecurityScan.DavFuzzing;
using Tidhold.SecurityScan.Seeding;

namespace Tidhold.SecurityScan.Tests;

public sealed class DavFuzzSetupTests : IAsyncLifetime
{
    private const string Origin = "https://localhost";
    private const string CanaryUri = "file:///C:/reports/dav-fuzz/xxe-canary.txt";

    private readonly ScanTargetFactory _factory = new();
    private HttpClient? _client;

    private HttpClient Client => _client ?? throw new InvalidOperationException("The client is created by InitializeAsync.");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false, BaseAddress = new Uri(Origin) });
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task PrepareAsync_WhenTheInstanceIsSeeded_ReturnsAFilesPasswordThatOpensWebDav()
    {
        var preparation = await new DavFuzzSetup(Client).PrepareAsync(await SeedAsync(), Origin, CanaryUri, Token);

        using var response = await PropfindAsync("/dav/" + preparation.Targets.Folder + "/", preparation.Credentials.Header(DavCredential.Files));

        response.StatusCode.Should().Be(HttpStatusCode.MultiStatus);
    }

    [Fact]
    public async Task PrepareAsync_WhenTheInstanceIsSeeded_ReturnsACalendarAndAnAddressBookTheCalendarsPasswordOpens()
    {
        var preparation = await new DavFuzzSetup(Client).PrepareAsync(await SeedAsync(), Origin, CanaryUri, Token);

        using var calendar = await PropfindAsync(preparation.Targets.CalendarPath, preparation.Credentials.Header(DavCredential.Calendars));
        using var addressBook = await PropfindAsync(preparation.Targets.AddressBookPath, preparation.Credentials.Header(DavCredential.Calendars));

        preparation.Targets.CalendarPath.Should().StartWith("/dav-calendars/");
        calendar.StatusCode.Should().Be(HttpStatusCode.MultiStatus);
        addressBook.StatusCode.Should().Be(HttpStatusCode.MultiStatus);
    }

    [Fact]
    public async Task RunAsync_WhenItFuzzesARealInstance_SendsRequestsAndTheInstanceStaysReady()
    {
        var preparation = await new DavFuzzSetup(Client).PrepareAsync(await SeedAsync(), Origin, CanaryUri, Token);
        using var raw = new HttpClient(new CanonicalUriHandler(_factory.Server.CreateHandler())) { BaseAddress = new Uri(Origin) };
        var fuzzer = new DavFuzzer(raw, new DavFuzzSettings { DelayBetweenRequests = TimeSpan.Zero }, new CountingClock());

        var run = await fuzzer.RunAsync(preparation, new DavFuzzPlan(Seed: 1, TimeSpan.FromSeconds(100), TimeSpan.FromSeconds(30), "canary-token"), Token);

        run.Requests.Should().BeGreaterThan(20);
        run.Statuses.Keys.Should().Contain(207);
        run.Findings.Should().NotContain(finding => finding.Kind == DavFindingKind.NotReady);
    }

    public ValueTask DisposeAsync()
    {
        _client?.Dispose();
        return _factory.DisposeAsync();
    }

    /// <summary>One second passes each time it is read: the length of the run is a number of requests, whatever the load of the machine.</summary>
    private sealed class CountingClock : TimeProvider
    {
        private long _seconds;

        public override long TimestampFrequency => 1;

        public override long GetTimestamp() => Interlocked.Increment(ref _seconds);
    }

    private async Task<ScanSession> SeedAsync()
    {
        var setupCode = await File.ReadAllTextAsync(Path.Combine(_factory.DataDirectory, "setup-code"), Token);
        return await new InstanceSeeder(Client, TimeProvider.System).SeedAsync(setupCode.Trim(), Token);
    }

    private async Task<HttpResponseMessage> PropfindAsync(string path, string? authorization)
    {
        using var request = new HttpRequestMessage(new HttpMethod("PROPFIND"), new Uri(path, UriKind.Relative))
        {
            Content = new StringContent("""<?xml version="1.0"?><d:propfind xmlns:d="DAV:"><d:allprop/></d:propfind>""", Encoding.UTF8, "application/xml"),
        };
        request.Headers.Add("Depth", "0");
        request.Headers.TryAddWithoutValidation("Authorization", authorization);
        return await Client.SendAsync(request, Token);
    }
}
