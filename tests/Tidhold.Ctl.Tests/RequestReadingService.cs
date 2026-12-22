namespace Tidhold.Ctl.Tests;

/// <summary>What the server does with a request file at its start, in the tests of the commands that leave one.</summary>
internal enum ServerAnswer
{
    /// <summary>Applies the request and deletes the file.</summary>
    Applies,

    /// <summary>Does not read the file, which stays in place.</summary>
    Ignores,

    /// <summary>Cannot apply the request, logs why and renames the file with the .refused extension.</summary>
    Refuses,
}

/// <summary>A service manager whose restart reads the request as the server does at its start, then answers as told.</summary>
internal sealed class RequestReadingService : IServiceControl
{
    public List<ServiceAction> Actions { get; } = [];

    public string RequestFile { get; set; } = string.Empty;

    public string? RequestSeenAtRestart { get; private set; }

    /// <summary>The permissions of the request when the server restarted, on systems that have them.</summary>
    public UnixFileMode? ModeSeenAtRestart { get; private set; }

    public ServerAnswer Answer { get; set; } = ServerAnswer.Applies;

    public string? Failure { get; set; }

    public async Task<string?> RunAsync(ServiceAction action, CancellationToken cancellationToken)
    {
        Actions.Add(action);
        if (Failure is not null || !File.Exists(RequestFile))
        {
            return Failure;
        }

        RequestSeenAtRestart = (await File.ReadAllTextAsync(RequestFile, cancellationToken)).ReplaceLineEndings("\n");
        ModeSeenAtRestart = OperatingSystem.IsWindows() ? null : File.GetUnixFileMode(RequestFile);
        switch (Answer)
        {
            case ServerAnswer.Applies:
                File.Delete(RequestFile);
                break;
            case ServerAnswer.Refuses:
                File.Move(RequestFile, RequestFile + ".refused", overwrite: true);
                break;
            default:
                break;
        }

        return null;
    }
}

/// <summary>A server that answers its checks, or fails them, after a restart.</summary>
internal sealed class ReadyServer(bool isReady) : IServerProbe
{
    public Task<IReadOnlyList<string>> CheckAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(isReady ? [] : ["/health/ready answered 503."]);

    public Task<bool> IsReadyAsync(CancellationToken cancellationToken) => Task.FromResult(isReady);
}
