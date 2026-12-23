using SharpFuzz;
using Tidhold.Fuzz;

// Run by AFL++ in the container of scripts/Test-Fuzz.ps1, with the name of one target. Each input arrives on the stream.
if (args is not [var name] || !FuzzTargets.Names.Contains(name, StringComparer.Ordinal))
{
    await Console.Error.WriteLineAsync($"Usage: Tidhold.Fuzz <target>. Targets: {string.Join(", ", FuzzTargets.Names)}.").ConfigureAwait(false);
    return 2;
}

Fuzzer.OutOfProcess.Run(stream =>
{
    using var input = new MemoryStream();
    stream.CopyTo(input);
    FuzzTargets.RunAsync(name, input.ToArray()).GetAwaiter().GetResult();
});
return 0;
