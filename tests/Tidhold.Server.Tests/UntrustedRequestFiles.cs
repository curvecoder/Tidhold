using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Win32.SafeHandles;
using Tidhold.Server.Hosting;

namespace Tidhold.Server.Tests;

/// <summary>A check of request files that distrusts every file, as the Linux check does for a file the server's account wrote.</summary>
internal sealed class UntrustedRequestFiles : IRequestFileAuthorCheck
{
    public const string Reason = "it belongs to the account 998, not to root.";

    public string? Refusal(string path, SafeFileHandle file) => Reason;

    /// <summary>Puts this check in place of the server's.</summary>
    public static void Use(IServiceCollection services) =>
        services.Replace(ServiceDescriptor.Singleton<IRequestFileAuthorCheck, UntrustedRequestFiles>());
}
