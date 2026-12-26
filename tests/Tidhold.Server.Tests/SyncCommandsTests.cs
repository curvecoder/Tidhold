extern alias cli;

using AwesomeAssertions;
using cli::Tidhold.Sync.Cli;
using Microsoft.Extensions.Logging.Abstractions;
using Tidhold.Sync;
using Tidhold.Sync.Profiles;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>The commands of tidhold-sync, against the real server (ADR 0059).</summary>
public sealed class SyncCommandsTests : IDisposable
{
    private readonly DirectoryInfo _place = Directory.CreateTempSubdirectory("tidhold-sync-cli-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Folder => Path.Combine(_place.FullName, "files");

    private SyncPlaces Places => new(Path.Combine(_place.FullName, "config"), Path.Combine(_place.FullName, "data"));

    public void Dispose() => _place.Delete(recursive: true);

    [Fact]
    public async Task Commands_WhenAFolderIsLinked_SynchroniseItThenForgetIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await ana.UploadAsync("from the server.txt")).Dispose();
        var password = (await CreateAppPasswordAsync(ana, "PC")).Password;
        Directory.CreateDirectory(Folder);
        await File.WriteAllTextAsync(Path.Combine(Folder, "from here.txt"), "one", Token);

        var connected = await RunAsync(factory, password, "connect", "https://localhost", "ana", Folder);
        var ran = await RunAsync(factory, password, "run", "--once");
        var names = await ana.NamesAsync(string.Empty);
        var profiles = Directory.EnumerateFiles(_place.FullName, "*", SearchOption.AllDirectories).Where(file => !file.StartsWith(Folder, StringComparison.Ordinal)).ToList();
        var leaked = profiles.Where(file => File.ReadAllText(file).Contains(password, StringComparison.Ordinal)).ToList();
        var forgotten = await RunAsync(factory, password, "disconnect");
        var after = await RunAsync(factory, password, "run", "--once");

        connected.Should().Be((0, connected.Output));
        ran.Code.Should().Be(0, ran.Output);
        ran.Output.Should().Contain("Up to date.");
        names.Should().BeEquivalentTo("from here.txt", "from the server.txt");
        File.Exists(Path.Combine(Folder, "from the server.txt")).Should().BeTrue();
        leaked.Should().BeEmpty("the password is never written as it is");
        forgotten.Code.Should().Be(0);
        after.Code.Should().Be(1);
        File.Exists(Path.Combine(Folder, "from here.txt")).Should().BeTrue();
    }

    [Fact]
    public async Task Connect_WhenThePasswordIsWrong_LinksNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var refused = await RunAsync(factory, "wrong", "connect", "https://localhost", "ana", Folder);

        refused.Code.Should().Be(1);
        File.Exists(Places.ProfileFile("main")).Should().BeFalse();
    }

    private async Task<(int Code, string Output)> RunAsync(TidholdServerFactory factory, string password, params string[] arguments)
    {
        var output = new StringWriter();
        await using (output)
        {
            var commands = new SyncCommands(Places, new SyncSettings { SettleTime = TimeSpan.Zero }, _ => factory.Server.CreateHandler(), () => password, output, NullLoggerFactory.Instance);
            var command = SyncCommandLine.Parse(arguments);
            command.Should().NotBeNull();
            return (await commands.RunAsync(command ?? throw new InvalidOperationException("Checked above."), Token), output.ToString());
        }
    }
}
