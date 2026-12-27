using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Tidhold.Ctl;
using Tidhold.Ctl.Backups;
using Tidhold.Ctl.Nextcloud;
using Tidhold.Server.Accounts;
using Tidhold.Server.Activity;
using Tidhold.Server.Blocking;
using Tidhold.Server.Calendars;
using Tidhold.Server.Dav;
using Tidhold.Server.Emergency;
using Tidhold.Server.Files;
using Tidhold.Server.Nextcloud;
using Tidhold.Server.Operations;
using Tidhold.Server.Push;
using Tidhold.Server.Settings;

namespace Tidhold.Fuzz;

/// <summary>
/// The parsers of Tidhold that read bytes chosen by someone else: a device, a client, a file in the data folder or a Nextcloud
/// (ADR 0053). Each target feeds them one input and must return without an exception the parser does not handle itself.
/// </summary>
public static class FuzzTargets
{
    // Large enough for any input AFL++ makes, so the fuzzer explores the parser rather than the size check in front of it.
    private const int MaximumBodyBytes = 1_048_576;
    private const int MaximumObjects = 1000;

    private static readonly Dictionary<string, Func<byte[], Task>> Targets = new(StringComparer.Ordinal)
    {
        ["icalendar"] = input => Text(input, text => CalendarObjectParser.Parse(text)),
        ["vcard"] = input => Text(input, text => VCardParser.Parse(text, "card.vcf")),
        ["calendar-file"] = input => SplitAsync(input, PimKind.Calendar),
        ["contacts-file"] = input => SplitAsync(input, PimKind.AddressBook),
        ["pim-xml"] = input => Run(() => PimRequestBody.ParseXml(input, MaximumBodyBytes)),
        ["dav-xml"] = PropertyNamesAsync,
        ["relative-path"] = RelativePaths,
        ["recovery-order"] = input => Run(() => AdministratorRecoveryOrder.Parse(Lines(input))),
        ["nextcloud-order"] = input => Run(() => NextcloudImportOrder.Parse(Lines(input))),
        ["nextcloud-result"] = input => Run(() => NextcloudImportResult.Parse(Lines(input))),
        ["backup-status"] = BackupStatus,
        ["backup-manifest"] = BackupManifestListing,
        ["release-version"] = input => Run(() => ReleaseVersion.TryParse(Encoding.UTF8.GetString(input))),
        ["push-device"] = PushDevice,
        ["dav-credentials"] = input => Run(() => AppPasswordAuthenticationHandler.ReadCredentials(Encoding.UTF8.GetString(input))),
        ["dav-destination"] = DavDestination,
        ["dav-if"] = DavIf,
        ["language"] = input => Run(() => _ = LanguageTag.TryParse(Encoding.UTF8.GetString(input), out _)),
        ["admin-values"] = AdministrationValues,
        ["nextcloud-address"] = NextcloudAddresses,
        ["release-archive"] = ReleaseArchiveAsync,
    };

    /// <summary>The names of the targets, as given to <c>Tidhold.Fuzz</c> and used for the folders of the corpus.</summary>
    public static IReadOnlyCollection<string> Names => Targets.Keys;

    /// <summary>Feeds <paramref name="input"/> to the target <paramref name="name"/>.</summary>
    public static Task RunAsync(string name, byte[] input) =>
        Targets.TryGetValue(name, out var target) ? target(input) : throw new ArgumentException($"No fuzz target is named {name}.", nameof(name));

    private static Task Run(Action parse)
    {
        parse();
        return Task.CompletedTask;
    }

    // Objects of a device are refused when they are not UTF-8, before any parser reads them (PimRequestBody.Utf8Text).
    private static Task Text(byte[] input, Action<string> parse) =>
        Run(() =>
        {
            if (PimRequestBody.Utf8Text(input) is { } text)
            {
                parse(text);
            }
        });

    // A browser gives a push address and two keys (ADR 0055): one per line here.
    private static Task PushDevice(byte[] input) =>
        Run(() =>
        {
            var lines = Lines(input);
            var policy = new PushEndpointPolicy(new PushOptions().AllowedServiceHosts, MaximumBodyBytes);
            policy.Accepts(lines[0]);
            PushSubscriptionKeys.Parse(lines.ElementAtOrDefault(1) ?? string.Empty, lines.ElementAtOrDefault(2) ?? string.Empty);
        });

    // The Destination header of a copy or move (RFC 4918 10.3), then the path base and a share name: one per line. What
    // DestinationOf keeps then goes through the same RelativePath rules as the request's own path.
    private static Task DavDestination(byte[] input) =>
        Run(() =>
        {
            var lines = Lines(input);
            var context = new DefaultHttpContext();
            context.Request.Headers["Destination"] = lines[0];
            if (lines.ElementAtOrDefault(1) is { Length: > 1 } pathBase && pathBase[0] == '/' && !pathBase.Contains('?', StringComparison.Ordinal))
            {
                context.Request.PathBase = new PathString(pathBase.TrimEnd('/'));
            }

            if (lines.ElementAtOrDefault(2) is { Length: > 0 } share)
            {
                DavPaths.UseShare(context, share);
            }

            DavPaths.DestinationIsAnotherPlace(context);
            if (DavPaths.DestinationOf(context) is { } destination)
            {
                RelativePath.Parse(destination, new FileNameRules(PortableNames: true, MaximumPathLength: 4096, IsWindows: false));
            }
        });

    private static Task DavIf(byte[] input) =>
        Run(() =>
        {
            var context = new DefaultHttpContext();
            context.Request.Headers["If"] = Encoding.UTF8.GetString(input);
            FileLockStore.SubmittedTokens(context.Request);
        });

    // Values typed in the administration: the first line chooses the reader, the rest is the value.
    private static Task AdministrationValues(byte[] input) =>
        Run(() =>
        {
            var text = Encoding.UTF8.GetString(input);
            var newline = text.IndexOf('\n', StringComparison.Ordinal);
            var (kind, value) = newline < 0 ? (text, string.Empty) : (text[..newline], text[(newline + 1)..]);
            Action read = kind switch
            {
                "blocked-range" => () => BlockedRange.Parse(value),
                "email" => () => EmailAddress.Parse(value),
                "ntfy-topic" => () => NtfyTopic.Parse(value, 8),
                _ => () => SettingValue(kind, value),
            };
            read();
        });

    private static void SettingValue(string kind, string value)
    {
        Type type = kind switch
        {
            "bool" => typeof(bool),
            "int" => typeof(int),
            "long" => typeof(long),
            "double" => typeof(double),
            "time" => typeof(TimeSpan),
            "enum" => typeof(DayOfWeek),
            "list" => typeof(string[]),
            _ => typeof(string),
        };
        _ = SettingValueFormat.TryParse(type, value, out _);
    }

    private static Task NextcloudAddresses(byte[] input) =>
        Run(() =>
        {
            var text = Encoding.UTF8.GetString(input);
            NextcloudAddress.Parse(text, allowHttp: false);
            NextcloudAddress.Parse(text, allowHttp: true);
        });

    // The input is the tar inside the release archive, compressed here so the fuzzer works on the entries rather than on
    // the gzip checksum. Each run extracts into its own folder, and nothing may appear beside the installation folder.
    private static async Task ReleaseArchiveAsync(byte[] input)
    {
        var sandbox = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"tidhold-fuzz-{Guid.NewGuid():N}"));
        try
        {
            var root = Directory.CreateDirectory(Path.Combine(sandbox.FullName, "install"));
            var archive = Path.Combine(sandbox.FullName, "release.tar.gz");
            var file = File.Create(archive);
            await using (file.ConfigureAwait(false))
            {
                var gzip = new GZipStream(file, CompressionLevel.Fastest);
                await using (gzip.ConfigureAwait(false))
                {
                    await gzip.WriteAsync(input).ConfigureAwait(false);
                }
            }

            var layout = new ReleaseLayout(Options.Create(new ReleasesOptions { InstallDirectory = root.FullName }), TimeProvider.System);
            await new ReleaseExtractor(layout).ExtractAsync(archive, allowDowngrade: true, CancellationToken.None).ConfigureAwait(false);

            var outside = sandbox.EnumerateFileSystemInfos("*", SearchOption.AllDirectories)
                .FirstOrDefault(entry => !string.Equals(entry.FullName, archive, StringComparison.Ordinal) && !(entry.FullName + Path.DirectorySeparatorChar).StartsWith(root.FullName + Path.DirectorySeparatorChar, StringComparison.Ordinal));
            if (outside is not null)
            {
                throw new InvalidOperationException($"The release archive wrote {outside.FullName} outside the installation folder.");
            }
        }
        finally
        {
            // The harness runs unprivileged, unlike tidholdctl: a folder extracted without owner rights would stop the cleanup.
            if (!OperatingSystem.IsWindows())
            {
                GiveOwnerAccess(sandbox);
            }

            sandbox.Delete(recursive: true);
        }
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static void GiveOwnerAccess(DirectoryInfo folder)
    {
        folder.UnixFileMode |= UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        foreach (var child in folder.EnumerateDirectories().Where(child => child.LinkTarget is null))
        {
            GiveOwnerAccess(child);
        }
    }

    private static string[] Lines(byte[] input) => Encoding.UTF8.GetString(input).Split('\n');

    private static async Task SplitAsync(byte[] input, PimKind kind)
    {
        using var reader = new StreamReader(new MemoryStream(input, writable: false), new UTF8Encoding(false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: false);
        try
        {
            await PimFileSplitter.SplitAsync(reader, kind, new PimSplitLimits(MaximumObjects, 262144, 33554432), CancellationToken.None).ConfigureAwait(false);
        }
        catch (DecoderFallbackException)
        {
            // The importer refuses a file that is not UTF-8 with this exception, as PimImporter.SplitAsync does: an expected
            // outcome for the fuzzer, not a failure.
        }
    }

    private static async Task PropertyNamesAsync(byte[] input)
    {
        using var body = new MemoryStream(input, writable: false);
        await DavRequestBody.PropertyNamesAsync(body, CancellationToken.None).ConfigureAwait(false);
    }

    private static Task RelativePaths(byte[] input) =>
        Run(() =>
        {
            var text = Encoding.UTF8.GetString(input);
            RelativePath.Parse(text, new FileNameRules(PortableNames: true, MaximumPathLength: 4096, IsWindows: false));
            RelativePath.Parse(text, new FileNameRules(PortableNames: false, MaximumPathLength: 260, IsWindows: true));
        });

    private static Task BackupStatus(byte[] input) => Run(() => IsWellFormedStatus(input));

    private static void IsWellFormedStatus(byte[] input)
    {
        try
        {
            JsonSerializer.Deserialize<BackupStatusReport>(input, JsonSerializerOptions.Web)?.IsWellFormed();
        }
        catch (JsonException)
        {
            // BackupStatusReader reports a status that is not JSON as damaged, with this exception: an expected outcome for the
            // fuzzer, not a failure.
        }
    }

    private static Task BackupManifestListing(byte[] input) => Run(() => BackupCatalog.Describe(new BackupCopy("copy", "/backups/copy", ManifestOf(input))));

    private static BackupManifest? ManifestOf(byte[] input)
    {
        try
        {
            return BackupCatalog.ManifestOf(input);
        }
        catch (JsonException)
        {
            // BackupCatalog lists a copy whose manifest is not JSON as a copy without a manifest, with this exception.
            return null;
        }
    }
}
