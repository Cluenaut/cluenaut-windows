using System.Diagnostics;
using Cluenaut.Capture.Input;
using Cluenaut.Shared;
using Cluenaut.Tray.SignIn;
using Cluenaut.Tray.Update;

namespace Cluenaut.Tray;

// What the window and the icon ask: connecting, and the settings.
internal sealed partial class TrayApp
{
    private const string SettingNotSaved = "The setting could not be saved";

    private const KeyModifiers AllModifiers = KeyModifiers.Alt | KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Windows;

    private async void ChooseAccount()
    {
        // While the browser is awaited, the entry cancels the sign-in.
        if (_signInAttempt is { } attempt)
        {
            attempt.Cancel();

            return;
        }

        if (_signingIn)
        {
            return;
        }

        _signingIn = true;
        _server?.Publish();

        try
        {
            if (_account.IsSignedIn)
            {
                var revoked = await _account.SignOutAsync(_stopping.Token);

                Say(
                    revoked
                        ? "Disconnected."
                        : "Disconnected this PC, but the server could not be reached to revoke its access. "
                          + "You can revoke it in the web app's settings.",
                    error: !revoked);
            }
            else
            {
                using var current = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
                _signInAttempt = current;
                _server?.Publish();

                var result = await _account.SignInAsync(Environment.MachineName, OpenBrowser, current.Token);

                Say(StatusText.Connect(result), error: result.Outcome != SignInOutcome.Signed);

                // Another account's captures may be waiting, and this account's too.
                if (result.Outcome == SignInOutcome.Signed)
                {
                    _queue.Resume();
                }

                _ = Task.Run(SyncStore);
            }
        }
        catch (OperationCanceledException)
        {
            // Quitting needs no message.
            if (!_stopping.IsCancellationRequested)
            {
                Say("Connecting cancelled.");
            }
        }
        finally
        {
            _signInAttempt = null;
            _signingIn = false;
            _server?.Publish();
        }
    }

    // What the window asks. It arrives on a pool thread; the state it touches belongs to the UI thread.
    // While quitting, the window closing sends a last command to a UI thread that is gone: ignore it.
    private void Handle(WindowCommand command) => PostToUi(() =>
    {
        switch (command.Kind)
        {
            case CommandKind.SignIn when !_account.IsSignedIn && !_signingIn:
            case CommandKind.SignOut when _account.IsSignedIn && !_signingIn:
            case CommandKind.CancelSignIn when _signInAttempt is not null:
                ChooseAccount();
                break;

            case CommandKind.SetHotkey
                when command.Hotkey is { } chord
                    && HotkeyChord.IsChoosable(chord.VirtualKey)
                    && (chord.Modifiers & ~AllModifiers) == 0:
                if (Persist(() => _settings.SaveHotkey(chord), "The key could not be saved"))
                {
                    _hotkey.Chord = chord;
                }

                break;

            case CommandKind.Quit:
                Quit();
                break;

            case CommandKind.UpdateNow:
                UpdateNow();
                break;

            case CommandKind.SetRecording:
                _hotkey.Paused = command.Flag;
                break;

            case CommandKind.SetCapturesFolder when command.Text is { } folder:
                ChangeCapturesFolder(folder.Trim());
                break;

            case CommandKind.SetCaptureLimits
                when command.Number is >= 1 and <= CaptureLimits.MaxCaptures and var captureCount
                    && command.Number2 is >= 1 and <= CaptureLimits.MaxMegabytes and var megabytes:
                if (Persist(() => _settings.SaveCaptureLimits(captureCount, megabytes), SettingNotSaved))
                {
                    _store.SetLimits(captureCount, megabytes * CaptureLimits.BytesPerMegabyte);
                }

                break;

            case CommandKind.SetMaxHeight when CaptureHeight.IsChoice(command.Number):
                // Applies to the captures taken afterwards.
                if (Persist(() => _settings.SaveMaxHeight(command.Number), SettingNotSaved))
                {
                    Volatile.Write(ref _maxHeight, command.Number ?? 0);
                }

                break;

            case CommandKind.SetOnlyWithLauncher:
                if (Persist(() => _settings.SaveOnlyWithLauncher(command.Flag), SettingNotSaved))
                {
                    _onlyWithLauncher = command.Flag;
                }

                break;

            case CommandKind.SetStartWithWindows when _startup is not null:
                try
                {
                    _startup.Set(command.Flag);
                }
                catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException)
                {
                    Say($"Starting with Windows could not be changed: {e.Message}", error: true);
                }

                break;
        }

        _server?.Publish();
    });

    // Update now is on offer for an installed copy while a newer version exists and no update is running.
    private bool CanUpdate =>
        !_updating
        && AppUpdate.Offer(_account.LatestVersion, CurrentVersion) is not null
        && _installedCopy.Value;

    // Downloads the installer of the newer version, checks it, runs it over this copy and quits. Whatever fails,
    // the running version stays. It runs on the UI thread, which the awaits return to.
    private async void UpdateNow()
    {
        if (!CanUpdate || AppUpdate.Offer(_account.LatestVersion, CurrentVersion) is not { } version)
        {
            return;
        }

        _updating = true;
        _server?.Publish();

        try
        {
            Say($"Downloading version {version.ToString(3)}…");
            var download = await new UpdateDownloader(_downloads, UpdateDownloader.DefaultFolder)
                .DownloadAsync(version, _stopping.Token);

            if (download.Installer is not { } installer)
            {
                Say($"The update failed: {download.Error} This version stays; the Download page is still there.", error: true);

                return;
            }

            // A capture still being taken is compressed within seconds. Give it that, but never hold the update
            // back with a question: what is waiting is in files, and the new version finds it at startup.
            for (var waited = 0; waited < 50 && _captures.InProgress > 0; waited++)
            {
                await Task.Delay(100, _stopping.Token);
            }

            if (!StartInstaller(installer))
            {
                Say("The installer could not be started. This version stays; the Download page is still there.", error: true);

                return;
            }

            _context.ExitThread();
        }
        catch (OperationCanceledException)
        {
            // Quitting needs no message.
        }
        finally
        {
            _updating = false;
            _server?.Publish();
        }
    }

    private static bool StartInstaller(string installer)
    {
        if (AppUpdate.InstallerArguments(AppContext.BaseDirectory) is not { } arguments)
        {
            return false;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(installer, arguments) { UseShellExecute = true });

            return process is not null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    // Saves a setting. A file that cannot be written is told to the user, and the setting stays as it was.
    private bool Persist(Action save, string failure)
    {
        try
        {
            save();

            return true;
        }
        catch (IOException e)
        {
            Say($"{failure}: {e.Message}", error: true);

            return false;
        }
    }
}
