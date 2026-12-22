using System.Net;
using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Blocking;

/// <summary>An address the sign-in protection has just locked out.</summary>
/// <param name="Partition">The address, or the IPv6 network, the failures were counted under.</param>
/// <param name="Address">Address of the client whose failure caused the lockout, as seen after the trusted proxies.</param>
/// <param name="Path">Request path of that failure, for the security log.</param>
internal sealed record LockoutNotice(string Partition, IPAddress? Address, string Path);

/// <summary>
/// Carries the lockouts from the requests to the worker that counts them and bans (ADR 0039). A request only queues its
/// lockout: the ban writes to the database, which the failed sign-in must not wait for.
/// </summary>
internal sealed class LockoutReports(IOptions<AutoBanOptions> options)
{
    // Lockouts are rare: one per address every few minutes at most. A full queue drops the newest, and the address stays
    // locked out by the sign-in protection as before.
    private readonly Channel<LockoutNotice> _notices = Channel.CreateBounded<LockoutNotice>(
        new BoundedChannelOptions(options.Value.QueueCapacity) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    public void Report(LockoutNotice notice) => _notices.Writer.TryWrite(notice);

    public IAsyncEnumerable<LockoutNotice> ReadAllAsync(CancellationToken cancellationToken) => _notices.Reader.ReadAllAsync(cancellationToken);
}
