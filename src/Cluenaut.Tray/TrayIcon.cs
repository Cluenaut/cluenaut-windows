using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Cluenaut.Tray;

/// <summary>The icon in the system tray, with its menu.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.ContextMenuStrip _menu = new();
    private readonly Forms.ToolStripMenuItem _account;
    private readonly Forms.NotifyIcon _icon;
    private readonly Drawing.Icon _normal = Load("tray.ico");
    private readonly Drawing.Icon _warning = Load("tray-problem.ico");

    /// <param name="newerVersion">The newer version that exists, or null. Read when the menu opens.</param>
    /// <param name="download">Opens the Download page.</param>
    /// <param name="canUpdate">Whether Update now is on offer. Read when the menu opens.</param>
    /// <param name="updateNow">Downloads the newer version and runs its installer.</param>
    /// <param name="account">The text of the sign-in entry, and whether it can be chosen. Read when the menu opens.</param>
    /// <param name="chooseAccount">Signs in or out, as the entry says.</param>
    /// <param name="failedCount">How many captures of the connected account failed for good. Read when the menu opens.</param>
    /// <param name="waiting">The number of waiting captures, in words. Read when the menu opens.</param>
    /// <param name="accounts">The captures kept for each account, read when the menu opens, for an entry to delete each.</param>
    /// <param name="deleteAccount">Deletes the captures of an account; it asks first.</param>
    public TrayIcon(
        Func<Version?> newerVersion,
        Action download,
        Func<bool> canUpdate,
        Action updateNow,
        Func<(string Text, bool Enabled)> account,
        Action chooseAccount,
        Func<int> failedCount,
        Action retryFailed,
        Action deleteFailed,
        Func<string> waiting,
        Func<IReadOnlyList<(string Account, int Count)>> accounts,
        Action<string> deleteAccount,
        Action open,
        Action quit)
    {
        var openItem = new Forms.ToolStripMenuItem("Open Cluenaut", null, (_, _) => open())
        {
            Font = new Drawing.Font(_menu.Font, Drawing.FontStyle.Bold),
        };
        _menu.Items.Add(openItem);
        var downloadItem = new Forms.ToolStripMenuItem("Download", null, (_, _) => download());
        var updateItem = new Forms.ToolStripMenuItem("Update now", null, (_, _) => updateNow());
        _menu.Items.Add(updateItem);
        _menu.Items.Add(downloadItem);
        var waitingItem = new Forms.ToolStripMenuItem("No captures waiting") { Enabled = false };
        _menu.Items.Add(waitingItem);
        _account = new Forms.ToolStripMenuItem("Connect", null, (_, _) => chooseAccount());
        _menu.Items.Add(_account);
        var retry = new Forms.ToolStripMenuItem("Retry failed captures", null, (_, _) => retryFailed());
        var delete = new Forms.ToolStripMenuItem("Delete failed captures", null, (_, _) => deleteFailed());
        _menu.Items.Add(retry);
        _menu.Items.Add(delete);
        var quitItem = new Forms.ToolStripMenuItem("Quit", null, (_, _) => quit());
        _menu.Items.Add(quitItem);
        var accountItems = new List<Forms.ToolStripItem>();

        _menu.Opening += (_, _) =>
        {
            (_account.Text, _account.Enabled) = account();
            waitingItem.Text = waiting();

            // Only while a newer version exists.
            var newer = newerVersion();
            downloadItem.Visible = newer is not null;
            downloadItem.Text = $"Download version {newer}…";

            // Only for an installed copy, which the installer can replace.
            updateItem.Visible = canUpdate();
            updateItem.Text = $"Update now to version {newer}";

            // Only while something failed for good.
            var failed = failedCount();
            retry.Visible = delete.Visible = failed > 0;
            retry.Text = $"Retry failed captures ({failed})";
            delete.Text = $"Delete failed captures ({failed})";

            // One entry for each account that has captures in the folder, which names the count.
            foreach (var item in accountItems)
            {
                _menu.Items.Remove(item);
                item.Dispose();
            }

            accountItems.Clear();

            foreach (var (email, count) in accounts())
            {
                var item = new Forms.ToolStripMenuItem(
                    $"Delete captures {StatusText.Owner(email)} ({count})…",
                    null,
                    (_, _) => deleteAccount(email));

                _menu.Items.Insert(_menu.Items.IndexOf(quitItem), item);
                accountItems.Add(item);
            }
        };

        _icon = new Forms.NotifyIcon
        {
            Icon = _normal,
            Text = "Cluenaut",
            ContextMenuStrip = _menu,
            Visible = true,
        };

        // A click on the icon opens the window; the right button shows the menu.
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                open();
            }
        };
    }

    private string? _problem;

    /// <summary>
    /// Changes the icon while there is a problem, and says what it is when the pointer rests on it. Call it
    /// with null once the problem is resolved. Call it on the thread of the icon.
    /// </summary>
    public void SetProblem(string? problem)
    {
        if (problem == _problem)
        {
            return;
        }

        _problem = problem;
        _icon.Icon = problem is null ? _normal : _warning;

        // The text of an icon holds at most 63 characters.
        var text = problem is null ? "Cluenaut" : $"Cluenaut: {problem}";
        _icon.Text = text.Length <= 63 ? text : text[..62] + "…";
    }

    /// <summary>Shows a short message beside the icon. Windows may hold it back while a game runs.</summary>
    public void Notify(string message, bool error = false) =>
        _icon.ShowBalloonTip(
            10_000,
            "Cluenaut",
            message,
            error ? Forms.ToolTipIcon.Error : Forms.ToolTipIcon.Info);

    public void Dispose()
    {
        // Hidden first, or the icon stays in the tray until the pointer passes over it.
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
        _normal.Dispose();
        _warning.Dispose();
    }

    /// <summary>One of the icons built into the program, at the size the notification area shows.</summary>
    internal static Drawing.Icon Load(string name)
    {
        using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The icon {name} is missing from the program.");

        return new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
    }
}
