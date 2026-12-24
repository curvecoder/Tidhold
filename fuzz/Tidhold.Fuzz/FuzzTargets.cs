using System.Text;
using System.Text.Json;
using Tidhold.Ctl;
using Tidhold.Ctl.Backups;
using Tidhold.Ctl.Nextcloud;
using Tidhold.Server.Calendars;
using Tidhold.Server.Dav;
using Tidhold.Server.Emergency;
using Tidhold.Server.Files;
using Tidhold.Server.Nextcloud;
using Tidhold.Server.Operations;
using Tidhold.Server.Push;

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

    private static string[] Lines(byte[] input) => Encoding.UTF8.GetString(input).Split('\n');

    private static async Task SplitAsync(byte[] input, PimKind kind)
    {
        using var reader = new StreamReader(new MemoryStream(input, writable: false), new UTF8Encoding(false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: false);
        try
        {
            await PimFileSplitter.SplitAsync(reader, kind, MaximumObjects, CancellationToken.None).ConfigureAwait(false);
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
