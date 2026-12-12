using Microsoft.Win32;

namespace Cluenaut.Tray;

/// <summary>
/// Starting with Windows, through the current user's <c>Run</c> key. It needs no administrator rights and
/// touches nothing else.
/// </summary>
/// <param name="keyPath">The key under <c>HKEY_CURRENT_USER</c>, which a test replaces with its own.</param>
/// <param name="command">What Windows runs at sign-in: the quoted path of this program.</param>
internal sealed class StartupRegistration(string keyPath, string valueName, string command)
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>For this program, or null if its path is unknown.</summary>
    public static StartupRegistration? ForThisProgram() =>
        Environment.ProcessPath is { } path ? new StartupRegistration(RunKey, "Cluenaut", Quote(path)) : null;

    /// <summary>Whether Windows starts this very program: a value left by a moved copy does not count.</summary>
    public bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath);

            return key?.GetValue(valueName) is string value
                && string.Equals(value, command, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <exception cref="System.Security.SecurityException">The registry refuses.</exception>
    /// <exception cref="UnauthorizedAccessException">The registry refuses.</exception>
    public void Set(bool enabled)
    {
        if (enabled)
        {
            using var key = Registry.CurrentUser.CreateSubKey(keyPath);
            key.SetValue(valueName, command);
        }
        else
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
            key?.DeleteValue(valueName, throwOnMissingValue: false);
        }
    }

    private static string Quote(string path) => $"\"{path}\"";
}
