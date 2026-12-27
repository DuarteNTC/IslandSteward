using System;
using System.Diagnostics;
using System.IO;

namespace IslandSteward.Planning;

/// <summary>Turns the PC off as soon as the game has closed.</summary>
public static class PowerOff
{
    /// <summary>
    /// The normal shutdown, the same as in the start menu: a program with unsaved work can still hold it up.
    /// With a waiting time of its own, shutdown.exe would close every program by force, so the waiting is done before it.
    /// </summary>
    public const string Command = "shutdown.exe /s /t 0";

    /// <summary>Runs a PowerShell command once a program has ended, or after a time if it does not end. Works on after this program has ended.</summary>
    public static Process? RunAfter(int processId, int mostSeconds, string command)
    {
        var system = Environment.SystemDirectory;
        var start = new ProcessStartInfo(Path.Combine(system, "WindowsPowerShell", "v1.0", "powershell.exe")) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = system };
        foreach (var argument in (string[])["-NoProfile", "-NonInteractive", "-Command", $"Wait-Process -Id {processId} -Timeout {mostSeconds} -ErrorAction SilentlyContinue; {command}"])
            start.ArgumentList.Add(argument);
        return Process.Start(start);
    }
}
