using System.Diagnostics;
using Cluenaut.Capture;
using Cluenaut.Shared;
using Cluenaut.Tray.SignIn;
using Cluenaut.Tray.Store;
using Cluenaut.Tray.Update;
using Cluenaut.Tray.Upload;
using Forms = System.Windows.Forms;

namespace Cluenaut.Tray;

/// <summary>
/// The tray app while it runs: what it holds, and how it starts and stops. The rest of it is in the other
/// files of this class, by concern: <c>Captures</c> for the captures and their folder, <c>Commands</c> for what
/// the window and the icon ask. The state belongs to the thread of the tray icon unless a comment says otherwise.
/// </summary>
internal sealed partial class TrayApp : IDisposable
{
    public const string Name = "Cluenaut";

    private const string TokenRefusedMessage =
        "The server refused this PC's device token: disconnected. Connect again to upload your captures.";

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(15);

    private readonly SettingsFile _settings;
    private readonly CaptureHotkey _hotkey;

    // The app lives in the tray, without a window, until the user quits. Windows Forms runs its message
    // loop, which the tray icon needs; the hotkey has a thread of its own.
    private readonly Forms.ApplicationContext _context = new();

    // Hands work to the thread of the tray icon from the others, and answers Restart Manager close requests.
    private readonly UiHost _ui;

    private readonly FeedbackSound _shutterSound = FeedbackSound.Shutter();
    private readonly FeedbackSound _errorSound = FeedbackSound.Error();
    private readonly HttpClient _client = HttpCaptureUploader.CreateClient(ServerAddress.FromBuild());
    private readonly AccountSession _account;
    private readonly CaptureTaker _captures;
    private readonly CaptureStore _store;
    private readonly UploadQueue _queue;
    private readonly HttpCaptureUploader _uploader;
    private readonly CancellationTokenSource _stopping = new();
    private readonly WindowLauncher _launcher = new();
    private readonly StartupRegistration? _startup = StartupRegistration.ForThisProgram();
    private readonly ActivityLog _activity = new();
    private readonly UpdateNotice _updates = new(CurrentVersion);
    private readonly HttpClient _downloads = UpdateDownloader.CreateClient(CurrentVersion);

    // Whether the installer can replace this copy: read once, because it looks at the disk.
    private readonly Lazy<bool> _installedCopy = new(() => AppUpdate.IsUpdatableCopy(AppContext.BaseDirectory));

    private bool _updating;

    // 0 is Original. Read on the capture thread and written on the UI thread.
    private int _maxHeight;

    private bool _onlyWithLauncher;
    private bool _signingIn;
    private CancellationTokenSource? _signInAttempt;

    // The last message, for the window; and the last problem found in the captures folder, said once.
    private string _notice = "";
    private string _storeNotice = "";

    private TrayIcon? _tray;
    private TrayServer? _server;

    /// <param name="hotkey">The capture hotkey, which this app disposes.</param>
    public TrayApp(SettingsFile settings, CaptureHotkey hotkey)
    {
        _settings = settings;
        _hotkey = hotkey;
        _ui = new UiHost(_context.ExitThread);
        _ = _ui.Handle;

        _account = new AccountSession(
            _client,
            DeviceTokenStore.Default,
            Console.WriteLine,
            settings.ReadAccount,
            settings.SaveAccount);
        _maxHeight = settings.ReadMaxHeight() ?? 0;
        _onlyWithLauncher = settings.ReadOnlyWithLauncher();
        _captures = new CaptureTaker(
            _shutterSound.Play,
            () => _account.Options,
            () => Volatile.Read(ref _maxHeight) is > 0 and var height ? height : null);

        // Captures wait here until the server confirms them. The user may choose the folder, and it is never
        // replaced by another one when it is unavailable.
        var limits = settings.ReadCaptureLimits();
        _store = new CaptureStore(
            settings.ReadCapturesFolder() ?? DefaultCapturesFolder,
            limits.Captures,
            limits.Megabytes * CaptureLimits.BytesPerMegabyte);
        _queue = new UploadQueue(() => _account.Email, _store);
        _uploader = new HttpCaptureUploader(_client, _account.Token, Console.WriteLine);

        // An upload that the server answers with a 401 pauses the queue; the app disconnects like it does at
        // startup. The captures stay, and upload once the user connects again.
        _queue.TokenRefused += () => PostToUi(() =>
        {
            _account.Refused();
            Say(TokenRefusedMessage, error: true);
        });

        // A capture the server refuses for good: say so, and the icon stays changed until it is retried or deleted.
        _queue.CaptureFailed += (capture, reason) => PostToUi(() =>
            Say(
                $"\"{capture.Program.ExecutableTitle}\" could not be uploaded ({reason}). Retry or delete it from the tray menu.",
                error: true));

        _queue.QuotaFull += () => PostToUi(() =>
            Say(
                "Your quota is full, so captures wait on this PC. Delete notes or discard drafts in the web app, and they upload.",
                error: true));
    }

    private static string DefaultCapturesFolder => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Cluenaut",
        "captures");

    private static Version CurrentVersion => typeof(TrayApp).Assembly.GetName().Version ?? new Version(0, 0);

    /// <summary>Runs the message loop of the tray icon until the user quits, and returns the exit code.</summary>
    public int Run()
    {
        // Ctrl-C in the console that started the app quits it, without the warning:
        // it is a deliberate stop. Cancelling the event lets the clean-up below run.
        ConsoleCancelEventHandler onCancel = (_, e) =>
        {
            e.Cancel = true;
            PostToUi(_context.ExitThread);
        };

        Console.CancelKeyPress += onCancel;

        var firstStart = _hotkey.Chord is null;
        var server = _server = new TrayServer(TrayLink.PipeName, BuildStatus, Handle, () => _ = Task.Run(RefreshAsync));

        using (_tray = new TrayIcon(
            () => UpdateNotice.Newer(_account.LatestVersion, CurrentVersion),
            OpenDownload,
            () => CanUpdate,
            UpdateNow,
            AccountItem,
            ChooseAccount,
            () => _queue.FailedCount,
            RetryFailed,
            DeleteFailed,
            WaitingSummary,
            _queue.CountsByAccount,
            DeleteAccountCaptures,
            OpenWindow,
            Quit))
        {
            _hotkey.Pressed += OnHotkeyPressed;

            // What an earlier update downloaded is no longer needed.
            _ = Task.Run(() => UpdateDownloader.Cleanup(UpdateDownloader.DefaultFolder));

            // The captures that waited when the app stopped, or that were copied into the folder, upload again.
            _ = Task.Run(SyncStore);

            var uploads = Task.Run(() => _queue.RunAsync(_uploader, _stopping.Token));
            var serving = Task.Run(() => server.RunAsync(_stopping.Token));

            // The window shows counts that change on their own: refresh it while it is open.
            using var ticker = new System.Threading.Timer(
                _ =>
                {
                    server.Publish();
                    PostToUi(() =>
                    {
                        _tray?.SetProblem(StatusText.Problem(_account.WasRefused, _queue.Stats));

                        // The latest version arrives at a refresh or when connecting.
                        if (_updates.Announce(_account.LatestVersion) is { } update)
                        {
                            Say(update);
                        }
                    });
                },
                null,
                TimeSpan.FromSeconds(1),
                TimeSpan.FromSeconds(1));

            // The options and the latest version come from the server: at start, then every quarter of an hour,
            // and whenever a window opens, so that what it shows is fresh.
            _ = Task.Run(async () =>
            {
                using var every = new PeriodicTimer(RefreshInterval);

                do
                {
                    await RefreshAsync();
                }
                while (await every.WaitForNextTickAsync(_stopping.Token).ConfigureAwait(false));
            });

            // A first start, or one without a key, has nothing to do until the user chooses.
            if (firstStart)
            {
                PostToUi(OpenWindow);
            }

            Forms.Application.Run(_context);

            Console.CancelKeyPress -= onCancel;

            // Lets an upload in progress stop before what it uses is disposed.
            _stopping.Cancel();
            try
            {
                Task.WhenAll(uploads, serving).Wait(TimeSpan.FromSeconds(2));
            }
            catch (AggregateException)
            {
                // A task that failed while quitting has nothing left to tell.
            }

            return 0;
        }
    }

    public void Dispose()
    {
        _hotkey.Dispose();
        _launcher.Dispose();
        _stopping.Dispose();
        _queue.Dispose();
        _captures.Dispose();
        _client.Dispose();
        _downloads.Dispose();
        _errorSound.Dispose();
        _shutterSound.Dispose();
        _ui.Dispose();
        _context.Dispose();
    }

    // Any thread may call it. While quitting, the UI thread may be gone: the work is then dropped.
    private void PostToUi(Action action)
    {
        try
        {
            if (_ui.IsHandleCreated && !_ui.IsDisposed)
            {
                _ui.BeginInvoke(action);
            }
        }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException)
        {
        }
    }

    // The message goes to the window if it is open, and beside the icon either way.
    private void Say(string message, bool error = false)
    {
        _notice = message;
        _activity.Add(message, DateTimeOffset.Now);
        _tray!.Notify(message, error);
        _server?.Publish();
    }

    // Captures that wait are in the captures folder and survive quitting; only one still being taken is lost.
    private void Quit()
    {
        var unsaved = _captures.InProgress;

        if (unsaved == 0 || QuitWarning.Confirm(unsaved))
        {
            _context.ExitThread();
        }
    }

    private void OpenWindow()
    {
        if (!_launcher.Open())
        {
            Say("The window cannot be opened: the Window folder next to this program is missing.", error: true);
        }
    }

    private void OpenDownload()
    {
        if (!OpenBrowser(new Uri(_client.BaseAddress!, "download")))
        {
            Say("The browser could not be opened.", error: true);
        }
    }

    private (string Text, bool Enabled) AccountItem() =>
        _signInAttempt is not null ? ("Cancel connecting", true)
        : _signingIn ? ("Disconnecting…", false)
        : (_account.IsSignedIn ? "Disconnect" : "Connect", true);

    private TrayStatus BuildStatus()
    {
        var now = DateTimeOffset.Now;
        var stats = _queue.Stats;
        var maxHeight = Volatile.Read(ref _maxHeight);

        return new TrayStatus
        {
            SignIn = _signInAttempt is not null ? SignInState.SigningIn
                : _signingIn ? SignInState.SigningOut
                : _account.IsSignedIn ? SignInState.SignedIn
                : SignInState.SignedOut,
            Account = StatusText.Account(_account.IsSignedIn, _account.Email),
            Connection = StatusText.Connection(_account.IsSignedIn, _account.Contact, stats.LastUpload, now),
            ConnectionWarning = StatusText.ConnectionWarning(_account.IsSignedIn, _account.Contact) ?? "",
            Version = StatusText.Version(_account.LatestVersion, CurrentVersion),
            Options = StatusText.Options(_account.Options),
            Uploads = StatusText.Uploads(stats, now),
            Queue = StatusText.Queue(stats, now),
            Setup = StatusText.Setup(_account.IsSignedIn, _hotkey.Chord is not null),
            Quota = StatusText.Quota(stats.Quota, now),
            Captures = StatusText.Captures(_store.Folder, FolderUsage(), _store.MaxCaptures, _store.MaxBytes, OtherAccounts()),
            Hotkey = _hotkey.Chord,
            StartWithWindows = _startup?.IsEnabled ?? false,
            CanUpdate = CanUpdate,
            MaxHeight = maxHeight > 0 ? maxHeight : null,
            CapturesFolder = _store.Folder,
            MaxCaptures = _store.MaxCaptures,
            MaxMegabytes = (int)(_store.MaxBytes / CaptureLimits.BytesPerMegabyte),
            OnlyWithLauncher = _onlyWithLauncher,
            Notice = _notice,
            Activity = _activity.Entries,
        };
    }

    // The options, the latest version and the account come from the server: the captures waiting may now be
    // allowed to go, so the folder is read again too.
    private async Task RefreshAsync()
    {
        try
        {
            var refusedBefore = _account.WasRefused;
            await _account.RefreshAsync(_stopping.Token);

            if (!refusedBefore && _account.WasRefused)
            {
                PostToUi(() => Say(TokenRefusedMessage, error: true));
            }

            // A full quota makes the queue wait for this.
            if (_account.Quota is { } quota)
            {
                _queue.NoteQuota(quota);
            }

            SyncStore();
            _server!.Publish();
        }
        catch (OperationCanceledException)
        {
            // Quitting.
        }
    }

    private static bool OpenBrowser(Uri address)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });

            return true;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
