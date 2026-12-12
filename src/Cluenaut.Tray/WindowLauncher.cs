using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Cluenaut.Tray;

/// <summary>
/// Opens the window process, which shows the status and the settings. It lives only while the window is
/// open: closing the window ends it, and with it the memory a window framework needs.
/// </summary>
internal sealed partial class WindowLauncher : IDisposable
{
    private const string FileName = "Cluenaut.Window.exe";

    private readonly string _path = Path.Combine(AppContext.BaseDirectory, FileName);
    private Process? _process;

    /// <summary>Starts the window, or brings the open one to the front.</summary>
    /// <returns>False if the window program cannot be started.</returns>
    public bool Open()
    {
        if (_process is { HasExited: false } running)
        {
            running.Refresh();

            if (running.MainWindowHandle != 0)
            {
                SetForegroundWindow(running.MainWindowHandle);
            }

            return true;
        }

        _process?.Dispose();
        _process = null;

        try
        {
            _process = Process.Start(new ProcessStartInfo(_path) { UseShellExecute = false });

            return _process is not null;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_process is { HasExited: false })
        {
            try
            {
                // The window exits when it loses the tray; this is only for a window that is stuck.
                _process.WaitForExit(1000);
            }
            catch (InvalidOperationException)
            {
            }
        }

        _process?.Dispose();
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);
}
