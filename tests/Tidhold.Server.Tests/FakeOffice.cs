namespace Tidhold.Server.Tests;

/// <summary>
/// A script that stands in for <c>soffice</c>: LibreOffice is not installed on the build machine. Like LibreOffice, it writes
/// <c>name.pdf</c> into the folder given before the source, which comes last.
/// </summary>
public static class FakeOffice
{
    public enum Behaviour
    {
        Converts,
        /// <summary>Writes no PDF and gives <see cref="Complaint"/> on its error output, as a sandbox that cannot start does.</summary>
        WritesNothing,
        Hangs,

        /// <summary>Writes the source it was given and the value of <see cref="Marker"/> into the PDF.</summary>
        Reports,
    }

    /// <summary>An environment variable of the test process that LibreOffice must not inherit.</summary>
    public const string Marker = "TIDHOLD_TEST_MARKER";

    /// <summary>What <see cref="Behaviour.WritesNothing"/> writes on its error output.</summary>
    public const string Complaint = "bwrap: Can't mount proc on /proc: Operation not permitted";

    public static string Create(string directory, Behaviour behaviour)
    {
        Directory.CreateDirectory(directory);
        if (OperatingSystem.IsWindows())
        {
            return CreateBatch(directory, behaviour);
        }

        var path = CreateShell(directory, behaviour);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }

    private static string CreateBatch(string directory, Behaviour behaviour)
    {
        var action = behaviour switch
        {
            Behaviour.Converts => """> "%outdir%\%name%.pdf" echo %%PDF-1.4 converted""",
            Behaviour.WritesNothing => $"echo {Complaint} 1>&2\r\nexit /b 1",
            Behaviour.Reports => $"""> "%outdir%\%name%.pdf" echo %%PDF-1.4 source=%source% marker=%{Marker}%""",
            _ => "ping -n 60 127.0.0.1 >nul",
        };
        var path = Path.Combine(directory, "soffice.cmd");
        File.WriteAllText(path, $"""
            @echo off
            set "prev="
            :loop
            if "%~1"=="" goto done
            set "outdir=%prev%"
            set "source=%~1"
            set "prev=%~1"
            shift
            goto loop
            :done
            for %%f in ("%source%") do set "name=%%~nf"
            {action}

            """);
        return path;
    }

    private static string CreateShell(string directory, Behaviour behaviour)
    {
        var action = behaviour switch
        {
            Behaviour.Converts => """printf '%%PDF-1.4 converted\n' > "$outdir/$name.pdf" """,
            Behaviour.WritesNothing => $"echo \"{Complaint}\" >&2\nexit 1",
            Behaviour.Reports => $$"""printf '%%PDF-1.4 source=%s marker=%s\n' "$source" "${{{Marker}}}" > "$outdir/$name.pdf" """,
            _ => "sleep 60",
        };
        var path = Path.Combine(directory, "soffice");
        File.WriteAllText(path, $$"""
            #!/bin/sh
            for a in "$@"; do outdir="$prev"; source="$a"; prev="$a"; done
            name=$(basename "$source"); name="${name%.*}"
            {{action}}

            """.ReplaceLineEndings("\n"));
        return path;
    }
}
