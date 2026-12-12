using Cluenaut.Capture;
using Cluenaut.Shared;
using Cluenaut.Tray.Store;
using Forms = System.Windows.Forms;

namespace Cluenaut.Tray;

// Taking a capture, and what happens to the captures in the folder.
internal sealed partial class TrayApp
{
    // Raised on the hotkey thread, which must return at once to see the next key.
    private void OnHotkeyPressed()
    {
        // The window in front at the moment of the press, read before anything else can change it.
        var window = WindowCapturer.ForegroundWindow();

        _ = Task.Run(() => TakeCaptureAsync(window));
    }

    private async Task TakeCaptureAsync(nint window)
    {
        try
        {
            // The user asked for captures only while a game launcher runs: otherwise the press is not ours.
            if (_onlyWithLauncher && !GameLaunchers.IsRunning())
            {
                return;
            }

            var capture = await _captures.TakeAsync(window);

            Console.WriteLine(Describe(capture));

            // Whatever the connection, the capture is kept. The email is kept from the last time the server said
            // it, so it is known offline too; without one, the next account to connect uploads the capture.
            _queue.Add(_store.Save(_account.Email ?? StoredCapture.NoAccount, capture));
        }
        catch (CaptureStoreException e)
        {
            // Never saved anywhere else.
            Refuse(
                e.Failure == StoreFailure.Full
                    ? "The captures folder is full: nothing was saved. Let the waiting captures upload, or delete some."
                    : $"{e.Message} Nothing was saved.");
        }
        catch (Exception e)
        {
            // Whatever failed, the user hears it and the app keeps running.
            _errorSound.Play();
            Console.Error.WriteLine($"Capture failed: {e.Message}");
        }
    }

    // A press that took no capture: the user hears it and reads why.
    private void Refuse(string message)
    {
        _errorSound.Play();
        PostToUi(() => Say(message, error: true));
    }

    private static string Describe(PendingCapture capture) =>
        $"{capture.CapturedAt:HH:mm:ss} \"{capture.Program.ExecutableTitle}\" "
        + $"({capture.Program.Executable ?? "unknown file"}): {capture.Image.Width} x {capture.Image.Height}, "
        + $"quality {capture.Image.Quality}, {capture.Image.Data.Length:N0} bytes, id {capture.Id}";

    // Puts what the captures folder holds into the queue, and says what is wrong with it, once. Called at
    // startup and whenever the account may have changed or the folder may be back. Any thread may call it.
    private void SyncStore()
    {
        var found = "";

        try
        {
            var listing = _store.List(_queue.IsKnown);

            foreach (var capture in listing.Captures)
            {
                _queue.Add(capture);
            }

            if (listing.Problems.Count > 0)
            {
                found = listing.Problems.Count == 1
                    ? $"1 file in the captures folder is not a capture and was left alone: {listing.Problems[0].Path}"
                    : $"{listing.Problems.Count} files in the captures folder are not captures and were left alone, "
                      + $"such as {listing.Problems[0].Path}";
            }
        }
        catch (CaptureStoreException e)
        {
            found = $"{e.Message} Waiting captures upload once it is back.";
        }

        // The account may have changed: the queue looks again for what it may send.
        _queue.Wake();

        if (found != _storeNotice)
        {
            _storeNotice = found;

            if (found.Length > 0)
            {
                PostToUi(() => Say(found, error: true));
            }
        }
    }

    // What the folder holds, or null if it cannot be read.
    private StoreUsage? FolderUsage()
    {
        try
        {
            return _store.Usage();
        }
        catch (CaptureStoreException)
        {
            return null;
        }
    }

    // The user chose another captures folder. It must be one the app can write to, and the captures in
    // the old one move only if the user agrees; otherwise they stay there and stop uploading.
    private void ChangeCapturesFolder(string folder)
    {
        if (string.Equals(
                System.IO.Path.TrimEndingDirectorySeparator(folder),
                System.IO.Path.TrimEndingDirectorySeparator(_store.Folder),
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (CaptureStore.Check(folder) is { } problem)
        {
            Say(problem, error: true);

            return;
        }

        var waiting = 0;

        try
        {
            waiting = _store.List().Captures.Count;
        }
        catch (CaptureStoreException)
        {
            // The old folder is unavailable: there is nothing to move.
        }

        var move = false;

        if (waiting > 0)
        {
            var answer = Forms.MessageBox.Show(
                $"Move the {StatusText.Count(waiting, "capture")} in {_store.Folder} to the new folder?\n\nIf you choose No, they stay where they are and no longer upload.",
                Name,
                Forms.MessageBoxButtons.YesNoCancel,
                Forms.MessageBoxIcon.Question);

            if (answer == Forms.DialogResult.Cancel)
            {
                return;
            }

            move = answer == Forms.DialogResult.Yes;
        }

        var previous = _settings.ReadCapturesFolder();

        try
        {
            _settings.SaveCapturesFolder(folder);

            if (move)
            {
                _store.MoveTo(folder);
            }
        }
        catch (CaptureStoreException e)
        {
            try
            {
                _settings.SaveCapturesFolder(previous);
            }
            catch (IOException)
            {
                // The folder in use is still the old one; the next start reads what was saved.
            }

            Say($"The captures were not moved, and the folder is unchanged: {e.Message}", error: true);

            return;
        }
        catch (IOException e)
        {
            Say($"The folder could not be saved: {e.Message}", error: true);

            return;
        }

        _store.SetFolder(folder);
        _queue.Reset();
        _storeNotice = "";
        _ = Task.Run(SyncStore);
        Say(move && waiting > 0 ? $"The captures folder is now {folder}. The captures moved with it." : $"The captures folder is now {folder}.");
    }

    private string WaitingSummary()
    {
        var waiting = _queue.WaitingCount;

        // Captures taken with no account known are not the connected account's yet: they wait for a connection.
        var unassigned = OtherAccounts().Where(c => c.Account.Length == 0).Sum(c => c.Count);

        if (waiting == 0 && unassigned > 0)
        {
            return $"{StatusText.Count(unassigned, "capture")} waiting for a connection";
        }

        return waiting switch
        {
            0 => "No captures waiting",
            1 => "1 capture waiting",
            _ => $"{waiting} captures waiting",
        };
    }

    private void RetryFailed()
    {
        var count = _queue.RetryFailed();

        Say($"{StatusText.Count(count, "failed capture")} will be sent again.");
    }

    private void DeleteFailed()
    {
        var count = _queue.FailedCount;

        if (count == 0)
        {
            return;
        }

        var question = count == 1
            ? "Delete the 1 capture that failed to upload? It cannot be recovered."
            : $"Delete the {count} captures that failed to upload? They cannot be recovered.";

        if (Confirm(question))
        {
            var deleted = _queue.DeleteFailed();

            Say(deleted == 1 ? "1 failed capture was deleted." : $"{deleted} failed captures were deleted.");
        }
    }

    // The accounts other than the connected one that have captures here.
    private List<(string Account, int Count)> OtherAccounts() =>
    [
        .. _queue.CountsByAccount().Where(IsWaitingForAnother),
    ];

    // Captures of another account, or taken with none while no account is connected. Once one is connected,
    // those taken with none upload under it, so they are not "other".
    private bool IsWaitingForAnother((string Account, int Count) captures) =>
        captures.Account.Length == 0 ? _account.Email is null : !SameAccount(captures.Account, _account.Email);

    // Asks first, naming the count: only the user deletes a capture, apart from the server's confirmation.
    private void DeleteAccountCaptures(string email)
    {
        var count = _queue.CountsByAccount()
            .Where(c => SameAccount(c.Account, email))
            .Sum(c => c.Count);

        if (count == 0)
        {
            return;
        }

        var question = $"Delete the {StatusText.Count(count, "capture")} {StatusText.Owner(email)}? They have not uploaded, and cannot be recovered.";

        if (Confirm(question))
        {
            var deleted = _queue.DeleteAccount(email);

            Say($"{StatusText.Count(deleted, "capture")} {StatusText.Owner(email)} {(deleted == 1 ? "was" : "were")} deleted.");
        }
    }

    private static bool SameAccount(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    // A question about deleting, which answers No unless the user chooses Yes.
    private static bool Confirm(string question) =>
        Forms.MessageBox.Show(
            question,
            Name,
            Forms.MessageBoxButtons.YesNo,
            Forms.MessageBoxIcon.Warning,
            Forms.MessageBoxDefaultButton.Button2) == Forms.DialogResult.Yes;
}
