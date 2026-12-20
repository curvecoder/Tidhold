using AwesomeAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace Tidhold.Server.Tests;

/// <summary>
/// Sign-in cookies, anti-forgery tokens, account links and unlocked public links are protected with keys that must
/// outlive restarts, updates and rollbacks (ADR 0016).
/// </summary>
public sealed class DataProtectionKeysTests : IDisposable
{
    private const string Purpose = "Tidhold.Tests.DataProtection";

    private readonly DirectoryInfo sharedData = Directory.CreateTempSubdirectory("tidhold-keys-data-");
    private readonly DirectoryInfo firstRelease = Directory.CreateTempSubdirectory("tidhold-release-1-");
    private readonly DirectoryInfo secondRelease = Directory.CreateTempSubdirectory("tidhold-release-2-");

    [Fact]
    public async Task Protect_WhenTheServerRuns_KeepsTheKeysInTheDataFolder()
    {
        await using (var factory = Release(firstRelease))
        {
            Protector(factory).Protect("session");
        }

        Directory.GetFiles(Path.Combine(sharedData.FullName, "keys"), "key-*.xml").Should().ContainSingle();
    }

    [Fact]
    public async Task Unprotect_WhenTheNextReleaseRunsFromAnotherFolder_ReadsWhatTheFormerReleaseProtected()
    {
        string protectedValue;
        await using (var factory = Release(firstRelease))
        {
            protectedValue = Protector(factory).Protect("session");
        }

        await using var next = Release(secondRelease);

        Protector(next).Unprotect(protectedValue).Should().Be("session");
    }

    [Fact]
    public async Task Protect_WhenAKeysFolderIsSet_KeepsTheKeysThere()
    {
        var keys = Path.Combine(sharedData.FullName, "elsewhere");
        await using (var factory = Release(firstRelease, keys))
        {
            Protector(factory).Protect("session");
        }

        Directory.GetFiles(keys, "key-*.xml").Should().ContainSingle();
    }

    [Fact]
    public void Start_WhenTheKeysFolderCannotBeCreated_StopsWithTheSettingName()
    {
        // Otherwise the server starts, passes its health checks, and refuses every sign-in.
        var blocked = Path.Combine(sharedData.FullName, "a-file");
        File.WriteAllText(blocked, "not a folder");
        using var factory = Release(firstRelease, Path.Combine(blocked, "keys"));

        var start = () => factory.CreateClient();

        start.Should().Throw<Exception>().Which.ToString().Should().Contain("Tidhold:DataProtection:KeysDirectory");
    }

    [Fact]
    public void Start_WhenTheKeysFolderDoesNotExist_CreatesItForTheServiceAccountOnly()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var keys = Path.Combine(sharedData.FullName, "new-keys");
        using var factory = Release(firstRelease, keys);

        factory.CreateClient().Dispose();

        File.GetUnixFileMode(keys).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    [Fact]
    public void Start_WhenOtherAccountsCanOpenTheKeysFolder_StopsWithTheSettingName()
    {
        // The keys are stored unencrypted on Linux: another account that reads them can forge sign-in cookies.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var keys = Directory.CreateDirectory(Path.Combine(sharedData.FullName, "open-keys"));
        File.SetUnixFileMode(keys.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        using var factory = Release(firstRelease, keys.FullName);

        var start = () => factory.CreateClient();

        start.Should().Throw<Exception>().Which.ToString().Should().Contain("Tidhold:DataProtection:KeysDirectory").And.Contain("other accounts");
    }

    [Fact]
    public void Start_WhenTheKeysFolderIsRelative_StopsWithTheSettingName()
    {
        using var factory = Release(firstRelease, "keys");

        var start = () => factory.CreateClient();

        start.Should().Throw<Exception>().Which.ToString().Should().Contain("Tidhold:DataProtection:KeysDirectory").And.Contain("absolute");
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var directory in new[] { sharedData, firstRelease, secondRelease })
        {
            directory.Delete(recursive: true);
        }
    }

    private static IDataProtector Protector(TidholdServerFactory factory) =>
        factory.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);

    private TidholdServerFactory Release(DirectoryInfo releaseFolder, string? keysDirectory = null)
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Storage:DataDirectory"] = sharedData.FullName,
        };
        if (keysDirectory is not null)
        {
            settings["Tidhold:DataProtection:KeysDirectory"] = keysDirectory;
        }

        return new TidholdServerFactory(settings, contentRoot: releaseFolder.FullName);
    }
}
