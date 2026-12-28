using System.Text;

namespace Tidhold.Ctl;

/// <summary>
/// Writes to the terminal while there is one. When an SSH connection drops during an update, writing the next line fails,
/// and the update would stop half-way for a message nobody can read any more.
/// </summary>
internal sealed class TerminalWriter(TextWriter terminal) : TextWriter
{
    private bool _isGone;

    public override Encoding Encoding => terminal.Encoding;

    public override void Write(char value) => TryWrite(() => terminal.Write(value));

    public override void Write(string? value) => TryWrite(() => terminal.Write(value));

    public override void WriteLine(string? value) => TryWrite(() => terminal.WriteLine(value));

    public override Task WriteLineAsync(string? value)
    {
        WriteLine(value);
        return Task.CompletedTask;
    }

    public override void Flush() => TryWrite(terminal.Flush);

    private void TryWrite(Action write)
    {
        if (_isGone)
        {
            return;
        }

        try
        {
            write();
        }
        catch (IOException)
        {
            // The terminal closed. The work goes on, and "tidholdctl status" tells where it ended.
            _isGone = true;
        }
    }
}
