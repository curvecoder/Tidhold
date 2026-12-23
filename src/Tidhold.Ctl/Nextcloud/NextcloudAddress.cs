namespace Tidhold.Ctl.Nextcloud;

/// <summary>Reads the address of a Nextcloud given on the command line.</summary>
internal static class NextcloudAddress
{
    /// <summary>The address, ending with a slash so that the paths of the API resolve below it, or the reason it cannot be used.</summary>
    /// <param name="text">The address as typed, such as <c>https://cloud.example.org</c>.</param>
    /// <param name="allowHttp">Whether plain http is accepted, for a Nextcloud reached over the local network only.</param>
    public static (Uri? Address, string? Error) Parse(string text, bool allowHttp)
    {
        if (!Uri.TryCreate(text, UriKind.Absolute, out var address) || address.Scheme is not ("https" or "http"))
        {
            return (null, "The address of Nextcloud must start with https://, such as https://cloud.example.org.");
        }

        // Over plain http the app password crosses the network in clear text, readable by anyone on the way.
        if (string.Equals(address.Scheme, "http", StringComparison.Ordinal) && !allowHttp)
        {
            return (null, "Plain http sends the app password in clear text. Give the https address of Nextcloud, or add --allow-http for a Nextcloud reached over your local network only.");
        }

        if (address.UserInfo.Length > 0)
        {
            return (null, "The address must not hold a user name or a password. Give the app password when tidholdctl asks for it.");
        }

        if (address.Query.Length > 0 || address.Fragment.Length > 0)
        {
            return (null, "The address must not hold a query or a fragment, only the place where Nextcloud answers.");
        }

        var builder = new UriBuilder(address);
        if (!builder.Path.EndsWith('/'))
        {
            builder.Path += "/";
        }

        return (builder.Uri, null);
    }
}
