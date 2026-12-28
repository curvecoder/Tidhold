using AwesomeAssertions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Tidhold.Ctl.Tests;

/// <summary>An installation folder in a temporary directory, with a scripted service manager and server.</summary>
internal sealed class ControlFixture : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("tidholdctl-tests-");

    public ControlFixture(int releasesToKeep = 3)
    {
        Clock.SetUtcNow(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));
        Options = Microsoft.Extensions.Options.Options.Create(new ReleasesOptions
        {
            InstallDirectory = Path.Combine(directory.FullName, "install"),
            DatabaseFile = Path.Combine(directory.FullName, "data", "tidhold.db"),
            BackupDirectory = Path.Combine(directory.FullName, "data", "backups"),
            ReleasesToKeep = releasesToKeep,
            SigningKeyFile = Path.Combine(directory.FullName, "release-signing.pub"),
        });
        File.WriteAllText(Options.Value.SigningKeyFile, TestReleaseKey.PublicPem);
        Directory.CreateDirectory(Options.Value.InstallDirectory);
        Directory.CreateDirectory(Options.Value.BackupDirectory);
        Layout = new ReleaseLayout(Options, Clock);
        Probe = new ScriptedServer(Layout);
        Deployer = new ReleaseDeployer(Layout, new ReleaseExtractor(Layout), Service, Probe, new DatabaseRestorer(Options, Clock), new UpdateFailureRecorder(Options, Clock, Output), Output, Options);
    }

    public FakeTimeProvider Clock { get; } = new();

    public IOptions<ReleasesOptions> Options { get; }

    public ReleaseLayout Layout { get; }

    public ScriptedService Service { get; } = new();

    public ScriptedServer Probe { get; }

    public StringWriter Output { get; } = new();

    public ReleaseDeployer Deployer { get; }

    public string Downloads => Path.Combine(directory.FullName, "downloads");

    public string Archive(string version) => ReleaseArchiveWriter.Write(Downloads, version);

    /// <summary>Installs the versions one after the other, a minute apart.</summary>
    public async Task InstallAsync(params string[] versions)
    {
        foreach (var version in versions)
        {
            Clock.Advance(TimeSpan.FromMinutes(1));
            (await Deployer.UpdateAsync(Archive(version), TestContext.Current.CancellationToken)).Should().BeTrue(Output.ToString());
        }
    }

    public void Dispose()
    {
        Output.Dispose();
        Remove(directory);
    }

    // Links are removed without following them, and read-only files made writable, so that tests may leave both.
    private static void Remove(DirectoryInfo folder)
    {
        foreach (var entry in folder.EnumerateFileSystemInfos())
        {
            switch (entry)
            {
                case DirectoryInfo { LinkTarget: not null } link:
                    link.Delete();
                    break;
                case DirectoryInfo child:
                    Remove(child);
                    break;
                default:
                    entry.Attributes = FileAttributes.Normal;
                    entry.Delete();
                    break;
            }
        }

        folder.Delete();
    }

    /// <summary>A service manager that records the actions it was asked for.</summary>
    internal sealed class ScriptedService : IServiceControl
    {
        public List<ServiceAction> Actions { get; } = [];

        /// <summary>Runs as the service is asked for an action, as a server that is shutting down still can.</summary>
        public Action<ServiceAction>? During { get; set; }

        /// <summary>The action the service manager reports as failed, as when Ctrl+C reached systemctl too.</summary>
        public ServiceAction? Failing { get; set; }

        public Task<string?> RunAsync(ServiceAction action, CancellationToken cancellationToken)
        {
            Actions.Add(action);
            During?.Invoke(action);
            return Task.FromResult(action == Failing ? "it was interrupted" : null);
        }
    }

    /// <summary>A server whose checks fail while one of the broken versions is the current release.</summary>
    internal sealed class ScriptedServer(ReleaseLayout layout) : IServerProbe
    {
        public HashSet<string> BrokenVersions { get; } = new(StringComparer.Ordinal);

        public Task<IReadOnlyList<string>> CheckAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult<IReadOnlyList<string>>(layout.Current is { } current && BrokenVersions.Contains(current.Value) ? ["/health/ready answered 503."] : []);
        }

        public Task<bool> IsReadyAsync(CancellationToken cancellationToken) => Task.FromResult(true);
    }
}
