using Tidhold.Packaging;

// Usage: Tidhold.Packaging <staging folder> <archive> [<executable path in the archive>...]
// Called by scripts/Publish-Server.ps1; a usage error is a mistake in that script.
if (args.Length < 2)
{
    await Console.Error.WriteLineAsync("Usage: Tidhold.Packaging <staging folder> <archive> [<executable path in the archive>...]").ConfigureAwait(false);
    return 2;
}

await ReleaseArchiveBuilder.WriteAsync(args[0], args[1], args[2..], CancellationToken.None).ConfigureAwait(false);
return 0;
