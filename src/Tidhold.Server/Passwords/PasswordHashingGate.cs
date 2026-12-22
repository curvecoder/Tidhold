using Microsoft.Extensions.Options;

namespace Tidhold.Server.Passwords;

/// <summary>
/// Bounds the Argon2id computations running at once, so that a burst of sign-ins fits in the memory of a small server: each
/// one fills <see cref="PasswordStorageOptions.HashMemoryMegabytes"/> while it runs (ADR 0043). A request waits for a free
/// computation for <see cref="PasswordStorageOptions.MaximumHashWait"/> at most, counted from the start of its
/// <see cref="PasswordCheckWait"/>, then gets a <see cref="PasswordHashingBusyException"/>.
/// </summary>
internal sealed class PasswordHashingGate(IOptions<PasswordStorageOptions> options, TimeProvider clock) : IDisposable
{
    private readonly SemaphoreSlim _slots = new(options.Value.MaximumConcurrentHashes, options.Value.MaximumConcurrentHashes);

    // Set while a request runs inside RunAsync: the hashes Identity computes for it, synchronously and deep inside its own
    // calls, use the computation the request already took instead of waiting for a second one.
    private readonly AsyncLocal<bool> _held = new();

    /// <summary>
    /// Starts the allowance of one password check. A check that takes other locks before its hash starts it first, so that
    /// the time spent in those locks counts too.
    /// </summary>
    public PasswordCheckWait StartWait() => new(clock, options.Value.MaximumHashWait);

    /// <summary>Runs <paramref name="work"/> with a whole allowance, for a check that takes no other lock first.</summary>
    public Task<T> RunAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken) => RunAsync(work, StartWait(), cancellationToken);

    /// <summary>
    /// Runs <paramref name="work"/>, which may hash passwords one after another, once a computation is free and within what
    /// is left of <paramref name="wait"/>. The wait is asynchronous and ends when the request is aborted.
    /// </summary>
    public async Task<T> RunAsync<T>(Func<Task<T>> work, PasswordCheckWait wait, CancellationToken cancellationToken)
    {
        if (_held.Value)
        {
            return await work().ConfigureAwait(false);
        }

        if (!await _slots.WaitAsync(wait.Remaining, cancellationToken).ConfigureAwait(false))
        {
            throw wait.Exceeded();
        }

        try
        {
            // Only this call and what it awaits see the change: an async method restores its caller's context on return.
            _held.Value = true;

            // Identity calls the hasher synchronously, in the part of the work that runs before its first real wait. Argon2id
            // then holds the thread for tens of milliseconds of processor work. On a one-processor server the thread pool has two
            // threads, so two computations on it would leave every other request waiting in its queue, the answers busy
            // included. That part runs on a thread of its own, and what follows the first wait goes back to the pool.
            return await Task.Factory.StartNew(work, cancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap().ConfigureAwait(false);
        }
        finally
        {
            _slots.Release();
        }
    }

    /// <summary>
    /// Runs one hash computation. Inside <see cref="RunAsync{T}(Func{Task{T}}, PasswordCheckWait, CancellationToken)"/> it uses
    /// the computation already taken. Elsewhere, such as a password set by a path that did not go through it, it blocks its
    /// thread for the same bounded wait: the memory bound holds on every path.
    /// </summary>
    public T Run<T>(Func<T> work)
    {
        if (_held.Value)
        {
            return work();
        }

        var wait = StartWait();
        if (!_slots.Wait(wait.Remaining))
        {
            throw wait.Exceeded();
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
}
