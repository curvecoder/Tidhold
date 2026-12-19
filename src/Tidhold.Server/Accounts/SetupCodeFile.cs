using Microsoft.Extensions.Options;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Accounts;

/// <summary>The file that shows the setup code to whoever can read the data folder.</summary>
internal sealed class SetupCodeFile(IOptions<StorageOptions> storage, IOptions<AccountOptions> accounts)
{
    public string Path => string.IsNullOrWhiteSpace(accounts.Value.SetupCodeFile)
        ? System.IO.Path.Combine(storage.Value.DataDirectory, "setup-code")
        : accounts.Value.SetupCodeFile;

    public async Task WriteAsync(string code, CancellationToken cancellationToken)
    {
        // Deleted first: the permissions below only apply to a new file, and an old one may be readable by others.
        Delete();
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            // Readable by the service account only: the code is enough to take over a fresh instance.
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        var stream = new FileStream(Path, options);
        await using (stream.ConfigureAwait(false))
        {
            var writer = new StreamWriter(stream);
            await using (writer.ConfigureAwait(false))
            {
                await writer.WriteLineAsync(code.AsMemory(), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    public void Delete() => File.Delete(Path);
}
