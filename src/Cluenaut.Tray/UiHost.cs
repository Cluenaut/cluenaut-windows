using Forms = System.Windows.Forms;

namespace Cluenaut.Tray;

/// <summary>
/// The hidden top-level window of the tray thread. It inherits from <see cref="Forms.Form"/> rather than a
/// plain <see cref="Forms.Control"/> so Windows Forms creates a real top-level HWND (enumerated by
/// <c>EnumWindows</c> and the Restart Manager) instead of parenting it to the message-only <c>ParkingWindow</c>.
/// It hands work to the tray thread and answers close requests when the installer updates or removes the app.
/// </summary>
internal sealed class UiHost : Forms.Form
{
    /// <summary>Found by the installer's <c>FindWindowByWindowName</c> to ask the tray process to exit cleanly.</summary>
    internal const string WindowTitle = "Cluenaut.Tray.Host";

    internal const int WmClose = 0x0010;
    internal const int WmQueryEndSession = 0x0011;
    internal const int WmEndSession = 0x0016;

    private readonly Action _onClose;

    public UiHost(Action onClose)
    {
        _onClose = onClose;
        ShowInTaskbar = false;
        FormBorderStyle = Forms.FormBorderStyle.None;
        StartPosition = Forms.FormStartPosition.Manual;
        Text = WindowTitle;
    }

    /// <summary>For tests, which exercise the message handling without creating a window handle.</summary>
    internal void Dispatch(ref Forms.Message message) => WndProc(ref message);

    protected override void WndProc(ref Forms.Message m)
    {
        switch (m.Msg)
        {
            case WmQueryEndSession:
                // Waiting captures are on disk: never hold back an update, uninstall or sign-out.
                m.Result = 1;
                return;

            case WmEndSession when m.WParam != 0:
            case WmClose:
                _onClose();
                m.Result = 0;
                return;
        }

        base.WndProc(ref m);
    }
}
