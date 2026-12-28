using AwesomeAssertions;
using FileForge.IO;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Tests;

/// <summary>Where the app password of a link is kept.</summary>
public sealed class PasswordStoreTests
{
    [Fact]
    public async Task Keep_WhenAKeyringTakesThePassword_DeletesTheFileOfATimeWithoutKeyring()
    {
        var state = Directory.CreateTempSubdirectory("tidhold-sync-password-");
        var file = Path.Combine(state.FullName, StateFiles.Password);
        await File.WriteAllTextAsync(file, "old", TestContext.Current.CancellationToken);
        var keyring = new MemoryKeyring();

        await PasswordStore.KeepAsync(keyring, state.FullName, "new", TestContext.Current.CancellationToken);

        keyring.Secret.Should().Be("new");
        File.Exists(file).Should().BeFalse();
        state.Delete(recursive: true);
    }

    [Fact]
    public async Task Adopt_WhenThePasswordIsStillInAFile_TakesItIntoTheKeyring()
    {
        var state = Directory.CreateTempSubdirectory("tidhold-sync-password-");
        var file = Path.Combine(state.FullName, StateFiles.Password);
        await new ProtectedFileStore(file).WriteSecretAsync("kept without a keyring", TestContext.Current.CancellationToken);
        var keyring = new MemoryKeyring();

        await PasswordStore.AdoptAsync(keyring, state.FullName, TestContext.Current.CancellationToken);

        keyring.Secret.Should().Be("kept without a keyring");
        File.Exists(file).Should().BeFalse();
        state.Delete(recursive: true);
    }

    [Fact]
    public async Task Adopt_WhenTheKeyringHoldsAnOlderPassword_TakesTheOneOfTheFile()
    {
        var state = Directory.CreateTempSubdirectory("tidhold-sync-password-");
        await new ProtectedFileStore(Path.Combine(state.FullName, StateFiles.Password)).WriteSecretAsync("given over SSH", TestContext.Current.CancellationToken);
        var keyring = new MemoryKeyring();
        await keyring.WriteSecretAsync("revoked", TestContext.Current.CancellationToken);

        await PasswordStore.AdoptAsync(keyring, state.FullName, TestContext.Current.CancellationToken);

        keyring.Secret.Should().Be("given over SSH", "a file stays only when it was written after the keyring");
        state.Delete(recursive: true);
    }

    private sealed class MemoryKeyring : ISecretStore
    {
        public string? Secret { get; private set; }

        public Task<string?> ReadSecretAsync(CancellationToken cancellationToken = default) => Task.FromResult(Secret);

        public Task WriteSecretAsync(string secret, CancellationToken cancellationToken = default)
        {
            Secret = secret;
            return Task.CompletedTask;
        }

        public Task ClearSecretAsync(CancellationToken cancellationToken = default)
        {
            Secret = null;
            return Task.CompletedTask;
        }
    }
}
