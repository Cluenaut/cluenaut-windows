using System.Diagnostics;

namespace Cluenaut.Tray;

/// <summary>Whether Steam, Epic Games or GOG Galaxy is running, by the names of their programs.</summary>
internal static class GameLaunchers
{
    // Process names, without ".exe": steam.exe, EpicGamesLauncher.exe and GalaxyClient.exe.
    private static readonly string[] Names = ["steam", "EpicGamesLauncher", "GalaxyClient"];

    /// <summary>Whether one of the launchers is among the names of the running programs.</summary>
    public static bool AnyRunning(IEnumerable<string> runningProgramNames) =>
        runningProgramNames.Any(running => Names.Contains(running, StringComparer.OrdinalIgnoreCase));

    /// <summary>Asks Windows now: a few milliseconds, so it is done at each press and never kept.</summary>
    public static bool IsRunning()
    {
        foreach (var name in Names)
        {
            var found = Process.GetProcessesByName(name);

            try
            {
                if (found.Length > 0)
                {
                    return true;
                }
            }
            finally
            {
                foreach (var process in found)
                {
                    process.Dispose();
                }
            }
        }

        return false;
    }
}
