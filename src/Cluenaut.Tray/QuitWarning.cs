using Forms = System.Windows.Forms;

namespace Cluenaut.Tray;

/// <summary>
/// Asks before quitting loses captures that are still being taken: they reach the captures folder only
/// once compressed. Captures already saved there need no warning.
/// </summary>
internal static class QuitWarning
{
    public static string Message(int captures) => captures == 1
        ? "1 capture is still being taken and will be lost. Quit anyway?"
        : $"{captures} captures are still being taken and will be lost. Quit anyway?";

    /// <returns>Whether to quit.</returns>
    public static bool Confirm(int captures) =>
        Forms.MessageBox.Show(
            Message(captures),
            "Cluenaut",
            Forms.MessageBoxButtons.YesNo,
            Forms.MessageBoxIcon.Warning,
            Forms.MessageBoxDefaultButton.Button2) == Forms.DialogResult.Yes;
}
