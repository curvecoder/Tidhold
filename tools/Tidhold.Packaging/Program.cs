using Tidhold.Packaging;

// Called by scripts/Publish-Server.ps1 and scripts/Publish-Sync.ps1. A usage error is a mistake in that script (ADR 0012, ADR 0017).
//   Tidhold.Packaging keys <private key file> <public key file>
//   Tidhold.Packaging sign <SHA256SUMS.txt> <private key file> <public key file>
//   Tidhold.Packaging sums <file>...
//   Tidhold.Packaging traces <staging folder> <path or word>...
//   Tidhold.Packaging <staging folder> <archive> [<executable path in the archive>...]
const string Usage = "Usage: Tidhold.Packaging keys <private key> <public key> | sign <SHA256SUMS.txt> <private key> <public key> | sums <file>... | traces <staging folder> <path or word>... | <staging folder> <archive> [<executable path in the archive>...]";

switch (args)
{
    case ["keys", var privateKey, var publicKey]:
        await ReleaseSigner.CreateKeysAsync(privateKey, publicKey, CancellationToken.None).ConfigureAwait(false);
        await Console.Out.WriteLineAsync($"Wrote {privateKey} (keep it secret and back it up) and {publicKey}.").ConfigureAwait(false);
        return 0;
    case ["sign", var sums, var privateKey, var publicKey]:
        await ReleaseSigner.SignAsync(sums, privateKey, publicKey, CancellationToken.None).ConfigureAwait(false);
        return 0;
    case ["sums", .. var files] when files.Length > 0:
        foreach (var file in files)
        {
            await ReleaseArchiveBuilder.RecordChecksumAsync(file, CancellationToken.None).ConfigureAwait(false);
        }

        return 0;
    case ["traces", var staging, .. var terms] when terms.Length > 0:
        var traces = await ReleaseTraceScanner.FindAsync(staging, terms, CancellationToken.None).ConfigureAwait(false);
        foreach (var trace in traces)
        {
            await Console.Error.WriteLineAsync($"{trace.File} holds {trace.Term}").ConfigureAwait(false);
        }

        return traces.Count == 0 ? 0 : 1;
    case ["keys" or "sign" or "sums" or "traces", ..]:
    case [] or [_]:
        await Console.Error.WriteLineAsync(Usage).ConfigureAwait(false);
        return 2;
    default:
        await ReleaseArchiveBuilder.WriteAsync(args[0], args[1], args[2..], CancellationToken.None).ConfigureAwait(false);
        return 0;
}
