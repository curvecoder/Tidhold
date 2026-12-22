using Microsoft.Extensions.Options;

namespace Tidhold.Server.Passwords;

/// <summary>
/// Bounds the Argon2id computations running at once, so that a burst of sign-ins fits in the memory of a small server: each
/// one fills <see cref="PasswordStorageOptions.HashMemoryMegabytes"/> while it runs (ADR 0043). A request waits for a free
/// computation for <see cref="PasswordStorageOptions.MaximumHashWait"/> at most, then gets a
/// <see cref="PasswordHashingBusyException"/>.
/// </summary>
internal sealed class PasswordHashingGate(IOptions<PasswordStorageOptions> options) : IDisposable
{
    private readonly SemaphoreSlim _slots = new(options.Value.MaximumConcurrentHashes, options.Value.MaximumConcurrentHashes);

    // Set while a request runs inside RunAsync: the hashes Identity computes for it, synchronously and deep inside its own
    // calls, use the computation the request already took instead of waiting for a second one.
    private readonly AsyncLocal<bool> _held = new();

    /// <summary>
    /// Runs <paramref name="work"/>, which may hash passwords one after another, once a computation is free. The wait is
    /// asynchronous and ends when the request is aborted.
    /// </summary>
    public async Task<T> RunAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        if (_held.Value)
        {
            return await work().ConfigureAwait(false);
        }

        var wait = options.Value.MaximumHashWait;
        if (!await _slots.WaitAsync(wait, cancellationToken).ConfigureAwait(false))
        {
            throw Busy(wait);
        }

        try
        {
            // Only this call and what it awaits see the change: an async method restores its caller's context on return.
            _held.Value = true;
            return await work().ConfigureAwait(false);
        }
        finally
        {
            _slots.Release();
        }
    }

    /// <summary>
    /// Runs one hash computation. Inside <see cref="RunAsync{T}"/> it uses the computation already taken. Elsewhere, such as a
    /// password set by a path that did not go through <see cref="RunAsync{T}"/>, it blocks its thread for the same bounded
    /// wait: the memory bound holds on every path.
    /// </summary>
    public T Run<T>(Func<T> work)
    {
        if (_held.Value)
        {
            return work();
        }

        var wait = options.Value.MaximumHashWait;
        if (!_slots.Wait(wait))
        {
            throw Busy(wait);
        }

        try
        {
            return work();
        }
        finally
        {
            _slots.Release();
        }
    }

    public void Dispose() => _slots.Dispose();

    // Retry-After is a whole number of seconds: the wait rounded up, so a client that retries at once does not just wait again.
    private static PasswordHashingBusyException Busy(TimeSpan wait) => new(new TimeSpan(Math.Max(1, (long)Math.Ceiling(wait.TotalSeconds)) * TimeSpan.TicksPerSecond));
}
