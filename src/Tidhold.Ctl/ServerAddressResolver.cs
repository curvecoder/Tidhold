using Microsoft.Extensions.Configuration;

namespace Tidhold.Ctl;

/// <summary>
/// Finds where the server answers on this machine: the first address of Urls in the server's settings file, else
/// ServerAddress. Reading Urls keeps one place for the address. A second copy in tidholdctl.json was forgotten when the
/// server moved off loopback, and every update then failed its checks against an address nobody listened on.
/// </summary>
internal static class ServerAddressResolver
{
    public static Uri Resolve(ReleasesOptions settings)
    {
        var urls = File.Exists(settings.ServerSettingsFile)
            ? new ConfigurationBuilder().AddJsonFile(settings.ServerSettingsFile, optional: true).Build()["Urls"]
            : null;
        if (string.IsNullOrWhiteSpace(urls))
        {
            return new Uri(settings.ServerAddress);
        }

        var first = urls.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[0];
        var reachable = ReplaceEveryAddressHost(first);
        if (!Uri.TryCreate(reachable, UriKind.Absolute, out var address) || address.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException($"Urls in {settings.ServerSettingsFile} is not an http or https address: {first}");
        }

        return address;
    }

    // A server listening on every address is reached through loopback. "*" and "+" are Kestrel's names for that.
    private static string ReplaceEveryAddressHost(string url)
    {
        foreach (var (host, loopback) in new[] { ("//0.0.0.0", "//127.0.0.1"), ("//*", "//127.0.0.1"), ("//+", "//127.0.0.1"), ("//[::]", "//[::1]") })
        {
            if (url.Contains(host, StringComparison.Ordinal))
            {
                return url.Replace(host, loopback, StringComparison.Ordinal);
            }
        }

        return url;
    }
}
