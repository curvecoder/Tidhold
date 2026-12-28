using System.IO.Pipes;

namespace Tidhold.Sync.Desktop.Desk;

/// <summary>
/// One application for each user. A second start asks the first one to show its window, which is also the way back to it on a
/// desktop without icons near the clock.
/// </summary>
/// <param name="name">Name shared by the starts of the same user.</param>
/// <param name="answerTime">Time the first one has to answer.</param>
internal sealed class SingleInstance(string name, TimeSpan answerTime)
{
    /// <summary>Asks the first application to show its window. False when there is none.</summary>
    public async Task<bool> ShowOtherAsync(CancellationToken cancellationToken)
    {
        var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await using (pipe.ConfigureAwait(false))
        {
            try
            {
                await pipe.ConnectAsync(answerTime, cancellationToken).ConfigureAwait(false);
                return true;
            }
            catch (Exception exception) when (exception is TimeoutException or IOException or UnauthorizedAccessException)
            {
                // Nobody listens: this application is the first one.
                return false;
            }
        }
    }

    /// <summary>Waits for later starts and calls <paramref name="onShow"/> for each.</summary>
    public async Task ListenAsync(Action onShow, CancellationToken cancellationToken)
    {
        NamedPipeServerStream? pipe = null;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    pipe ??= Open();
                    await WaitAsync(pipe, cancellationToken).ConfigureAwait(false);
                    var answered = pipe;
                    pipe = null;
                    await using (answered.ConfigureAwait(false))
                    {
                        // Before the one that answered ends: on Linux, the last one would take with it the starts already queued.
                        pipe = Open();
                        onShow();
                    }
                }
                catch (IOException)
                {
                    // The wait keeps a name that stays unusable from filling the processor.
                    await Task.Delay(answerTime / 10, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                }
                catch (UnauthorizedAccessException)
                {
                    // Another user of the computer took the name: only the return to a hidden window is lost.
                    return;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    // The application ends, and nobody can ask for its window any more.
                    return;
                }
            }
        }
        finally
        {
            if (pipe is not null)
            {
                await pipe.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private NamedPipeServerStream Open() =>
        new(name, PipeDirection.In, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    private static async Task WaitAsync(NamedPipeServerStream pipe, CancellationToken cancellationToken)
    {
        try
        {
            await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (IOException)
        {
            // The other start left in the instant before it was waited for. It asked for the window all the same.
        }
    }
}
