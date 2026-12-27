using Microsoft.Playwright;

namespace Tidhold.Tests.E2E;

/// <summary>Holds the requests of one method of a page until the test lets them go, as a slow network or a long deletion would.</summary>
internal sealed class HeldRequests : IAsyncDisposable
{
    private readonly IPage _page;
    private readonly string _address;
    private readonly string _method;
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _count;
    private bool _refused;

    private HeldRequests(IPage page, string address, string method)
    {
        _page = page;
        _address = address;
        _method = method;
    }

    /// <summary>How many requests were sent so far.</summary>
    public int Count => Volatile.Read(ref _count);

    public static Task<HeldRequests> OfDeletesAsync(IPage page, string address) => OfAsync(page, address, "DELETE");

    public static async Task<HeldRequests> OfAsync(IPage page, string address, string method)
    {
        var held = new HeldRequests(page, address, method);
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
        if (string.Equals(route.Request.Method, _method, StringComparison.Ordinal))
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
