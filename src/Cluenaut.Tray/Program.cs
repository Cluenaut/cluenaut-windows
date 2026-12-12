using System.ComponentModel;
using Cluenaut.Tray.SignIn;
using Forms = System.Windows.Forms;

namespace Cluenaut.Tray;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        // A second copy would take, and upload, every capture twice.
        using var instance = new Mutex(initiallyOwned: true, @"Local\Cluenaut.Tray", out var isOnlyCopy);

        if (!isOnlyCopy)
        {
            Forms.MessageBox.Show(
                $"{TrayApp.Name} is already running. Look for its icon in the system tray.",
                TrayApp.Name,
                Forms.MessageBoxButtons.OK,
                Forms.MessageBoxIcon.Information);

            return 0;
        }

        var settings = SettingsFile.Default;
        CaptureHotkey hotkey;

        try
        {
            // Until the user chooses one, no key takes a capture.
            hotkey = new CaptureHotkey(settings.ReadHotkey());
        }
        catch (Win32Exception e)
        {
            Forms.MessageBox.Show(
                $"The capture hotkey cannot be used: {e.Message}",
                TrayApp.Name,
                Forms.MessageBoxButtons.OK,
                Forms.MessageBoxIcon.Error);

            return 1;
        }

        using var app = new TrayApp(settings, hotkey);

        return app.Run();
    }
}
