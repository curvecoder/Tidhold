namespace Tidhold.Server.Tests;

/// <summary>
/// A script that stands in for the sandbox wrapper of thumbnails (bubblewrap is not on the build machine): it records the
/// command it was given, then runs it, hangs, or plays a process taken over by a crafted image that leaves another file
/// than a thumbnail.
/// </summary>
public static class FakeSandbox
{
    public const string CallFile = "called.txt";

    public enum Behaviour
    {
        Runs,
        Hangs,
        Forges,
        CannotStart,
    }

    public static string Create(string directory, Behaviour behaviour)
    {
        Directory.CreateDirectory(directory);
        if (OperatingSystem.IsWindows())
        {
            var batch = Path.Combine(directory, "sandbox.cmd");
            var action = behaviour switch
            {
                Behaviour.Hangs => "ping -n 60 127.0.0.1 >nul",
                Behaviour.CannotStart => "exit /b 1",
                Behaviour.Forges => "echo not a thumbnail> \"%~3\\thumbnail.webp\"\r\nexit /b 0",
                _ => "%*\r\nexit /b %errorlevel%",
            };
            File.WriteAllText(batch, $"@echo off\r\necho %*> \"%~dp0{CallFile}\"\r\n{action}\r\n");
            return batch;
        }

        var script = Path.Combine(directory, "sandbox");
        var command = behaviour switch
        {
            Behaviour.Hangs => "sleep 60",
            Behaviour.CannotStart => "exit 1",
            Behaviour.Forges => "for work; do :; done\necho 'not a thumbnail' > \"$work/thumbnail.webp\"",
            _ => "exec \"$@\"",
        };
        File.WriteAllText(script, $"#!/bin/sh\necho \"$@\" > \"$(dirname \"$0\")/{CallFile}\"\n{command}\n");
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return script;
    }
}
