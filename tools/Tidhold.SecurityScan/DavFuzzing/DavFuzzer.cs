using System.Text;

namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>How long a run lasts, from which seed, and the token of the canary file.</summary>
internal sealed record DavFuzzPlan(int Seed, TimeSpan Duration, TimeSpan RequestTimeout, string CanaryToken);

/// <summary>The counts of a run: requests, answers by status, and requests that got no answer.</summary>
internal sealed class DavRunTally
{
    private readonly Dictionary<int, int> _statuses = [];

    public int Requests { get; private set; }

    public int Unanswered { get; private set; }

    public int FailuresInRow { get; private set; }

    public IReadOnlyDictionary<int, int> Statuses => _statuses;

    public void Add(DavOutcome outcome)
    {
        Requests++;
        if (outcome.Status is { } status)
        {
            _statuses[status] = _statuses.GetValueOrDefault(status) + 1;
            FailuresInRow = 0;
        }
        else if (outcome.TimedOut || outcome.ConnectionLost)
        {
            Unanswered++;
            FailuresInRow++;
        }
    }

    public void ResetFailures() => FailuresInRow = 0;
}

/// <summary>
/// Sends generated requests to the instance, one at a time, for the planned time, and records the answers that are findings.
/// At the end, checks that the instance still answers its readiness check.
/// </summary>
internal sealed class DavFuzzer(HttpClient client, DavFuzzSettings settings, TimeProvider time)
{
    private const string UploadsPath = "/dav-sync/uploads/";
    private const string ReadinessPath = "/health/ready";

    // Paths are sent as generated: without this, Uri would resolve dot segments, unescape and turn backslashes into slashes
    // before the server sees them, and the traversal attempts would never reach it.
    private static readonly UriCreationOptions RawPath = new() { DangerousDisablePathAndQueryCanonicalization = true };

    private byte[]? _answer;

    public async Task<DavFuzzRun> RunAsync(DavFuzzPreparation preparation, DavFuzzPlan plan, CancellationToken cancellationToken)
    {
        var generator = new DavRequestGenerator(plan.Seed, settings);
        var log = new DavFindingLog();
        var tally = new DavRunTally();
        var lockTokens = new List<string>();
        var uploads = new List<string>();
        var started = time.GetTimestamp();
        while (time.GetElapsedTime(started) < plan.Duration)
        {
            if (tally.Requests % settings.RequestsBetweenRestores == 0)
            {
                await RestoreTargetsAsync(preparation, plan, cancellationToken).ConfigureAwait(false);
            }

            var request = generator.Next(preparation.Targets with { LockTokens = lockTokens, UploadIds = uploads });
            var (outcome, lockToken, upload) = await SendAsync(request, preparation, plan, cancellationToken).ConfigureAwait(false);
            tally.Add(outcome);
            if (DavOutcomeClassifier.Classify(request, outcome, settings.DavBodyLimitBytes) is { } kind)
            {
                log.Record(request, outcome, kind);
            }

            Keep(lockTokens, lockToken, settings.KeptLockTokens);
            Keep(uploads, upload, settings.KeptUploads);
            if (await HasStoppedAsync(tally, preparation.Targets.Origin, plan, cancellationToken).ConfigureAwait(false))
            {
                break;
            }

            if (settings.DelayBetweenRequests > TimeSpan.Zero)
            {
                await Task.Delay(settings.DelayBetweenRequests, time, cancellationToken).ConfigureAwait(false);
            }
        }

        if (await ReadinessProblemAsync(preparation.Targets.Origin, plan, cancellationToken).ConfigureAwait(false) is { } problem)
        {
            log.RecordRunProblem(DavFindingKind.NotReady, problem);
        }

        return new DavFuzzRun(plan.Seed, (int)plan.Duration.TotalSeconds, tally.Requests, tally.Statuses, tally.Unanswered, log.Findings);
    }

    // A server that stopped answering would turn the rest of the run into a list of lost connections: after a few failures
    // in a row, the run asks the readiness check and stops when it fails too.
    private async Task<bool> HasStoppedAsync(DavRunTally tally, string origin, DavFuzzPlan plan, CancellationToken cancellationToken)
    {
        if (tally.FailuresInRow < settings.FailuresBeforeHealthCheck)
        {
            return false;
        }

        tally.ResetFailures();
        return await ReadinessProblemAsync(origin, plan, cancellationToken).ConfigureAwait(false) is not null;
    }

    private async Task<(DavOutcome Outcome, string? LockToken, string? Upload)> SendAsync(DavRequest request, DavFuzzPreparation preparation, DavFuzzPlan plan, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(preparation.Targets.Origin + request.Path, in RawPath, out var address))
        {
            // Not a URI HttpClient can send: the server never sees it, so it says nothing about the server.
            return (DavOutcome.Unsent(), null, null);
        }

        using var message = DavRequestMessage.Create(request, address, preparation.Credentials);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(plan.RequestTimeout);
        try
        {
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            var leaked = await HoldsCanaryAsync(response, plan.CanaryToken, timeout.Token).ConfigureAwait(false);
            var outcome = DavOutcome.Answered((int)response.StatusCode, leaked, response.Headers.RetryAfter is not null);
            return (outcome, LockTokenOf(response), UploadOf(response));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (DavOutcome.Timeout(), null, null);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            // The connection was closed or reset before the answer ended. The classifier decides whether that was expected.
            return (DavOutcome.Lost(), null, null);
        }
    }

    private async Task<bool> HoldsCanaryAsync(HttpResponseMessage response, string canaryToken, CancellationToken cancellationToken)
    {
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            // One buffer for the run: a new one of this size for each answer would keep the garbage collector busy.
            var buffer = _answer ??= new byte[settings.ResponseReadLimitBytes];
            var length = 0;
            int read;
            while (length < buffer.Length && (read = await stream.ReadAsync(buffer.AsMemory(length), cancellationToken).ConfigureAwait(false)) > 0)
            {
                length += read;
            }

            return buffer.AsSpan(0, length).IndexOf(Encoding.ASCII.GetBytes(canaryToken)) >= 0;
        }
    }

    private static string? LockTokenOf(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Lock-Token", out var values) ? values.FirstOrDefault()?.Trim().TrimStart('<').TrimEnd('>') : null;

    // The address of an upload in parts the server just began ends with its identifier.
    private static string? UploadOf(HttpResponseMessage response) =>
        response.Headers.Location?.OriginalString is { } location && location.Contains(UploadsPath, StringComparison.Ordinal)
            ? location[(location.LastIndexOf('/') + 1)..]
            : null;

    private static void Keep(List<string> tokens, string? token, int kept)
    {
        if (string.IsNullOrEmpty(token))
        {
            return;
        }

        tokens.Add(token);
        if (tokens.Count > kept)
        {
            tokens.RemoveAt(0);
        }
    }

    // The fuzzer deletes and moves what it aims at. Putting the seeded folder and file back keeps later requests on real
    // entries. The answers are not judged: these are ordinary requests, and a lock left by the fuzzer may refuse them.
    private async Task RestoreTargetsAsync(DavFuzzPreparation preparation, DavFuzzPlan plan, CancellationToken cancellationToken)
    {
        var targets = preparation.Targets;
        DavRequest[] restores =
        [
            new(0, "MKCOL", $"/dav/{targets.Folder}/", "/dav/{path}", [], ReadOnlyMemory<byte>.Empty, DavCredential.Files, string.Empty, ExceedsLimit: false),
            new(0, "PUT", $"/dav/{targets.File}", "/dav/{path}", [], "A file for the security scan."u8.ToArray(), DavCredential.Files, string.Empty, ExceedsLimit: false),
        ];
        foreach (var restore in restores)
        {
            await SendAsync(restore, preparation, plan, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Asks the readiness check of the instance.</summary>
    /// <returns>Why the instance is not ready, or null when it answers 200.</returns>
    private async Task<string?> ReadinessProblemAsync(string origin, DavFuzzPlan plan, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(plan.RequestTimeout);
        try
        {
            using var response = await client.GetAsync(new Uri(origin + ReadinessPath), timeout.Token).ConfigureAwait(false);
            return response.IsSuccessStatusCode ? null : $"{ReadinessPath} answered {(int)response.StatusCode} after the fuzzing.";
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return $"{ReadinessPath} did not answer within {plan.RequestTimeout.TotalSeconds} seconds after the fuzzing.";
        }
        catch (HttpRequestException exception)
        {
            return $"{ReadinessPath} could not be reached after the fuzzing: {exception.Message}";
        }
    }
}
