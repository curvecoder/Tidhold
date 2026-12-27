using Microsoft.Playwright;

namespace Tidhold.Tests.E2E;

/// <summary>Holds the DELETE requests of a page until the test lets them go, as a deletion of thousands of files would last.</summary>
internal sealed class HeldRequests : IAsyncDisposable
{
    private readonly IPage _page;
    private readonly string _address;
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _count;
    private bool _refused;

    private HeldRequests(IPage page, string address)
    {
        _page = page;
        _address = address;
    }

    /// <summary>How many requests were sent so far.</summary>
    public int Count => Volatile.Read(ref _count);

    public static async Task<HeldRequests> OfDeletesAsync(IPage page, string address)
    {
        var held = new HeldRequests(page, address);
        await page.RouteAsync(address, held.HoldAsync);
        return held;
    }

    public void Release() => _released.TrySetResult();

    /// <summary>Answers the held requests as the server does when a file cannot be deleted.</summary>
    public void Refuse()
    {
        _refused = true;
        Release();
    }

    public async ValueTask DisposeAsync()
    {
        // The page is shared between the tests: a request left waiting would hold the next one.
        Release();
        await _page.UnrouteAsync(_address);
    }

    private async Task HoldAsync(IRoute route)
    {
        if (string.Equals(route.Request.Method, "DELETE", StringComparison.Ordinal))
        {
            Interlocked.Increment(ref _count);
            await _released.Task;
            if (_refused)
            {
                await route.FulfillAsync(new RouteFulfillOptions
                {
                    Status = 409,
                    ContentType = "application/problem+json",
                    Body = """{"title":"This change cannot be made.","status":409,"detail":"A file could not be deleted."}""",
                });
                return;
            }
        }

        await route.ContinueAsync();
    }
}
